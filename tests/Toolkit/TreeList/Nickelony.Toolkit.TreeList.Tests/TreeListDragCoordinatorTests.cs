using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListDragCoordinatorTests
{
	private const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

	private readonly ScriptedDragPolicy _policy = new();
	private readonly DragHub _hub = new();
	private readonly FakeTimeProvider _clock = new();
	private readonly List<Exception> _faults = [];

	private static TreeListTestHost CreateHost()
	{
		return new([
			TreeListTestHost.Folder("src", TreeListTestHost.File("a.cs"), TreeListTestHost.File("b.cs")),
			TreeListTestHost.Folder("docs", TreeListTestHost.File("readme")),
			TreeListTestHost.File("c"),
			TreeListTestHost.File("d"),
		]);
	}

	private TreeListDragCoordinator<FakeNode, string> CreateCoordinator(TreeListTestHost host, TreeListDragCoordinatorOptions? options = null)
	{
		return new(
			controller: host.Controller,
			hub: _hub,
			sourcePolicy: _policy,
			dropPolicy: _policy,
			options,
			timeProvider: _clock,
			reportFault: _faults.Add
		);
	}

	private static DragPayload ExternalFiles(params string[] filePaths) => new DragHub().ReadPayload(null, filePaths, null);

	[TestMethod]
	public void StartDrag_OfTheSelectedRows_CreatesASessionInRowOrder()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.SelectRow(3, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Primary);

		coordinator.HandlePress(2, InputModifiers.None);
		SystemDragRequest? request = coordinator.StartDrag();

		Assert.IsNotNull(request);
		Assert.AreSequenceEqual(["c", "d"], request.Session.Keys.ToArray());

		Assert.AreEqual("2 items", request.Label);
		Assert.AreEqual(Both, request.AllowedEffects);
		Assert.AreSame(request.Session, _hub.Active);
		Assert.AreSame(request.Session, _hub.ReadPayload(request.DescriptorText, [], null).Session);
	}

	[TestMethod]
	public void StartDrag_OfSeveralRows_LabelsTheDragWithTheItemCountFormatOfTheDragOptions()
	{
		using TreeListTestHost host = CreateHost();

		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(
			host,
			TreeListDragCoordinatorOptions.Default with
			{
				Drag = DragOptions.Default with { ItemCountFormat = new PluralText("de", "{0} Elemente") },
			}
		);

		host.Controller.SelectRow(3, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Primary);

		coordinator.HandlePress(2, InputModifiers.None);

		Assert.AreEqual("2 Elemente", coordinator.StartDrag()?.Label);
	}

	[TestMethod]
	public void StartDrag_UsesTheLabelOfTheSingleItemOrThePolicy()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		coordinator.HandlePress(2, InputModifiers.None);

		Assert.AreEqual("c", coordinator.StartDrag()?.Label);

		coordinator.HandleDragFinished(TransferEffects.None);
		_policy.Label = "Custom";
		coordinator.HandlePress(2, InputModifiers.None);

		Assert.AreEqual("Custom", coordinator.StartDrag()?.Label);
	}

	[TestMethod]
	public void StartDrag_OnOneOfSeveralSelectedRows_DragsAllOfThem()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.SelectRow(2, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		coordinator.HandlePress(3, InputModifiers.None);
		SystemDragRequest? request = coordinator.StartDrag();

		Assert.AreEqual(2, request?.Session.Items.Count);
		Assert.AreEqual(2, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void HandleRelease_AfterAPressOnOneOfSeveralSelectedRows_SelectsOnlyThatRow()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.SelectRow(2, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		coordinator.HandlePress(3, InputModifiers.None);
		coordinator.HandleRelease(3, InputModifiers.None);

		Assert.AreSequenceEqual(["d"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void StartDrag_WhileADragRuns_StartsNoSecondDrag()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		coordinator.HandlePress(2, InputModifiers.None);
		_ = coordinator.StartDrag();

		coordinator.HandlePress(3, InputModifiers.None);

		Assert.IsNull(coordinator.StartDrag());
	}

	[TestMethod]
	public void StartDrag_WhenThePolicyAllowsNoEffect_StartsNothing()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.AllowedEffects = TransferEffects.None;

		coordinator.HandlePress(2, InputModifiers.None);

		Assert.IsNull(coordinator.StartDrag());
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public void StartDrag_WithoutAPress_StartsNothing()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		Assert.IsNull(coordinator.StartDrag());
	}

	[TestMethod]
	public void StartDrag_OfATreeWithoutASourcePolicy_StartsNothing()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = new(host.Controller, _hub);

		coordinator.HandlePress(2, InputModifiers.None);

		Assert.IsNull(coordinator.StartDrag());
	}

	[TestMethod]
	public void StartDrag_CarriesTheFilePathsOfThePolicy()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.Files = ["C:\\root\\c"];
		coordinator.HandlePress(2, InputModifiers.None);

		Assert.AreSequenceEqual(["C:\\root\\c"], coordinator.StartDrag()?.FilePaths.ToArray());
	}

	[TestMethod]
	public void HandleDragOver_OnACollapsedContainer_HighlightsItsRow()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TransferEffects effect = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 10.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.Move, effect);
		Assert.AreEqual(DropIndicatorKind.Item, coordinator.State.Indicator);
		Assert.AreEqual(0, coordinator.State.IndicatorIndex);
		Assert.IsTrue(coordinator.State.IsAccepted);
	}

	[TestMethod]
	public async Task HandleDragOver_OnAnExpandedContainer_HighlightsItsSubtree()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		await host.Controller.ExpandAsync("src");

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(DropIndicatorKind.Subtree, coordinator.State.Indicator);
		Assert.AreEqual(3, coordinator.State.IndicatorCount);
	}

	[TestMethod]
	public void HandleDragOver_OverEmptySpace_TargetsTheWholeList()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: DropHit.None,
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(DropIndicatorKind.Target, coordinator.State.Indicator);
		Assert.IsTrue(_policy.Decided[0].Position.IsRoot);
	}

	[TestMethod]
	public void HandleDragOver_InAReorderableTree_DrawsALineBetweenRows()
	{
		using TreeListTestHost host = CreateHost();

		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(
			host,

			TreeListDragCoordinatorOptions.Default with
			{
				ZonePolicy = DropZonePolicy.Reorderable,
			}
		);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 2, Fraction: 0.8, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(DropIndicatorKind.Line, coordinator.State.Indicator);
		Assert.AreEqual(2, coordinator.State.IndicatorIndex);
		Assert.IsTrue(coordinator.State.IsIndicatorBelow);
	}

	[TestMethod]
	public void HandleDragOver_OverALeafInASortedTree_BubblesToTheParentFolder()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.ToggleRow(0);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual("src", _policy.Decided[0].Position.TargetKey);
		Assert.IsTrue(_policy.Decided[0].Position.IsBubbled);
	}

	[TestMethod]
	public void HandleDragOver_WhenThePolicyRejects_ShowsTheReasonAndNoIndicator()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Reject("Read-only.");

		TransferEffects effect = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.AreEqual(DropIndicatorKind.None, coordinator.State.Indicator);
		Assert.AreEqual("Read-only.", coordinator.State.Hint);
		Assert.IsFalse(coordinator.State.IsAccepted);
	}

	[TestMethod]
	public void HandleDragOver_ShowsTheHintOfAnAcceptedDrop()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Copy) with { Hint = "Copy to src" };

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual("Copy to src", coordinator.State.Hint);
		Assert.AreEqual(TransferEffects.Copy, coordinator.State.Effect);
	}

	[TestMethod]
	public void HandleDragOver_RefusesAnEffectThatTheSystemDoesNotAllow()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TransferEffects effect = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Copy,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.None, effect);
	}

	[TestMethod]
	public void HandleDragOver_WhenThePolicyThrows_RejectsAndReportsTheFault()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => throw new InvalidOperationException("broken");

		TransferEffects effect = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public void HandleDragOver_NearTheEdge_ReportsTheAutoScrollStep()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 3.0,
			viewportHeight: 400.0
		);

		Assert.IsLessThan(0.0, coordinator.State.AutoScrollStep);
	}

	[TestMethod]
	public void HandleDragLeave_ClearsTheFeedback()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		coordinator.HandleDragLeave();

		Assert.AreEqual(DropState.Idle, coordinator.State);
	}

	[TestMethod]
	public void FeedbackChanged_IsRaisedOnlyWhenTheFeedbackChanges()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		int raised = 0;
		coordinator.StateChanged += (_, _) => raised++;

		for (int step = 0; step < 3; step++)
		{
			_ = coordinator.HandleDragOver(
				payload: ExternalFiles("x"),
				hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
				modifiers: InputModifiers.None,
				allowedEffects: Both,
				pointerY: 100.0,
				viewportHeight: 400.0
			);
		}

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task HandleDrop_OnTheDraggedItemItself_IsRefusedBeforeThePolicyIsAsked()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		await host.Controller.ExpandAsync("src");
		host.Controller.SelectRow(0, InputModifiers.None);
		coordinator.HandlePress(0, InputModifiers.None);

		SystemDragRequest request = coordinator.StartDrag()!;
		DragPayload payload = _hub.ReadPayload(request.DescriptorText, [], null);

		TransferEffects overItself = coordinator.HandleDragOver(
			payload,
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		TransferEffects overChild = coordinator.HandleDragOver(
			payload,
			hit: new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.None, overItself);
		Assert.AreEqual(TransferEffects.None, overChild);
		Assert.IsEmpty(_policy.Decided);
	}

	[TestMethod]
	public async Task HandleDrop_Accepted_RunsThePolicyAndCompletesTheSessionOnce()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.SelectRow(2, InputModifiers.None);
		coordinator.HandlePress(2, InputModifiers.None);

		SystemDragRequest request = coordinator.StartDrag()!;
		DragPayload payload = _hub.ReadPayload(request.DescriptorText, [], null);

		_policy.DropAnswer = _ => TransferResult.Completed(TransferEffects.Move, ["c"]);

		DropResult drop = coordinator.HandleDrop(
			payload,
			hit: new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		coordinator.HandleDragFinished(drop.Effect);
		TransferResult result = await drop.Completion;
		await request.Session.Completion;

		Assert.AreEqual(TransferEffects.Move, drop.Effect);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.HasCount(1, _policy.Dropped);
		Assert.HasCount(1, _policy.Completed);
		Assert.AreEqual("docs", _policy.Dropped[0].Position.TargetKey);
		Assert.IsTrue(_policy.Dropped[0].IsFromTarget);
		Assert.AreEqual(TransferOutcome.Completed, request.Session.Completion.Result.Outcome);
	}

	[TestMethod]
	public async Task HandleDragFinished_WhileTheWorkOfTheDropRuns_FreesTheHubForTheNextDrag()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<TransferResult> work = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_policy.DropWork = () => work.Task;

		host.Controller.SelectRow(2, InputModifiers.None);
		coordinator.HandlePress(2, InputModifiers.None);

		SystemDragRequest first = coordinator.StartDrag()!;
		DragPayload payload = _hub.ReadPayload(first.DescriptorText, [], null);

		DropResult drop = coordinator.HandleDrop(
			payload,
			hit: new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		coordinator.HandleDragFinished(drop.Effect);

		Assert.IsNull(_hub.Active);
		Assert.IsNotNull(_hub.ReadPayload(first.DescriptorText, [], null).Session);

		host.Controller.SelectRow(3, InputModifiers.None);
		coordinator.HandlePress(3, InputModifiers.None);

		Assert.IsNotNull(coordinator.StartDrag());

		work.SetResult(TransferResult.Completed(TransferEffects.Move, []));
		_ = await drop.Completion;

		await TestPolling.UntilAsync(() => _hub.ReadPayload(first.DescriptorText, [], null).Session is null, TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task HandleDrop_SelectsTheKeysThatTheTargetReports()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DropAnswer = _ => TransferResult.Completed(TransferEffects.Copy, ["c", "d"]);

		DropResult drop = coordinator.HandleDrop(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		_ = await drop.Completion;

		Assert.AreSequenceEqual(["c", "d"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public async Task HandleDrop_ThatReportsNoKeys_KeepsTheSelectionOfTheTarget()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.SelectRow(2, InputModifiers.None);

		DropHit hit = new(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1);

		foreach (
			TransferResult answer in new[]
			{
				TransferResult.Canceled(),
				TransferResult.Failed("disk full"),
				TransferResult.Completed(TransferEffects.Copy, []),
			}
		)
		{
			_policy.DropAnswer = _ => answer;

			DropResult drop = coordinator.HandleDrop(payload: ExternalFiles("x"), hit, modifiers: InputModifiers.None, allowedEffects: Both);
			_ = await drop.Completion;

			Assert.AreSequenceEqual(["c"], [.. host.Controller.SelectedKeys], answer.Outcome.ToString());
		}
	}

	[TestMethod]
	public async Task HandleDrop_Refused_ReturnsNoEffectAndRunsNothing()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Reject();

		DropResult drop = coordinator.HandleDrop(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		Assert.AreEqual(TransferEffects.None, drop.Effect);
		Assert.AreEqual(TransferOutcome.Canceled, (await drop.Completion).Outcome);
		Assert.IsEmpty(_policy.Dropped);
	}

	[TestMethod]
	public async Task HandleDrop_WhenThePolicyThrows_CompletesWithAFailureAndReportsIt()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DropAnswer = _ => throw new IOException("disk full");

		DropResult drop = coordinator.HandleDrop(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferOutcome.Failed, result.Outcome);
		Assert.AreEqual("disk full", result.Message);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public void HandleDrop_OfAnExternalPayload_ReachesThePolicyAsFilePaths()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_ = coordinator.HandleDrop(
			payload: ExternalFiles("C:\\a.txt", "C:\\b.txt"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Copy
		);

		DropRequest offer = _policy.Decided[0];

		Assert.IsTrue(offer.Payload.IsExternal);
		Assert.AreSequenceEqual(["C:\\a.txt", "C:\\b.txt"], [.. offer.Payload.FilePaths]);
	}

	[TestMethod]
	public void HandleDragFinished_WithoutADrop_CancelsTheSessionAndEndsTheHubDrag()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		coordinator.HandlePress(2, InputModifiers.None);
		DragSession session = coordinator.StartDrag()!.Session;

		coordinator.HandleDragFinished(TransferEffects.None);

		Assert.AreEqual(TransferOutcome.Canceled, session.Completion.Result.Outcome);
		Assert.IsNull(_hub.Active);
		Assert.AreEqual(TransferOutcome.Canceled, _policy.Completed[0].Outcome);
	}

	[TestMethod]
	public void HandleDragFinished_AfterADropOnAnotherApplication_ReportsTheEffectWithoutNewKeys()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		coordinator.HandlePress(2, InputModifiers.None);
		DragSession session = coordinator.StartDrag()!.Session;

		coordinator.HandleDragFinished(TransferEffects.Move);

		Assert.AreEqual(TransferOutcome.Completed, session.Completion.Result.Outcome);
		Assert.AreEqual(TransferEffects.Move, session.Completion.Result.Effect);
		Assert.IsEmpty(session.Completion.Result.NewKeys);
		Assert.IsTrue(session.Completion.Result.IsReported);
		Assert.IsNull(_hub.Active);
	}

	[TestMethod]
	public async Task HandleDrop_OnATreeOfThisProcess_IsNotReportedByTheSystem()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		host.Controller.SelectRow(2, InputModifiers.None);
		coordinator.HandlePress(2, InputModifiers.None);

		SystemDragRequest request = coordinator.StartDrag()!;
		DragPayload payload = _hub.ReadPayload(request.DescriptorText, [], null);

		DropResult drop = coordinator.HandleDrop(
			payload,
			hit: new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		coordinator.HandleDragFinished(drop.Effect);
		_ = await drop.Completion;

		Assert.IsFalse((await request.Session.Completion).IsReported);
		Assert.IsFalse(_policy.Completed[0].IsReported);
	}

	[TestMethod]
	public void Tick_ExpandsAHoveredCollapsedContainerAfterTheDelay()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		_clock.Advance(TimeSpan.FromMilliseconds(400));
		coordinator.Tick();
		Assert.AreEqual(4, host.Controller.RowCount);

		_clock.Advance(TimeSpan.FromMilliseconds(200));
		coordinator.Tick();
		Assert.AreEqual(6, host.Controller.RowCount);
	}

	[TestMethod]
	public void Tick_AfterThePointerMovedToAnotherContainer_RestartsTheDelay()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		_clock.Advance(TimeSpan.FromMilliseconds(400));

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 120.0,
			viewportHeight: 400.0
		);

		_clock.Advance(TimeSpan.FromMilliseconds(400));
		coordinator.Tick();

		Assert.AreEqual(4, host.Controller.RowCount);
	}

	[TestMethod]
	public void Tick_WhenThePolicyDoesNotAskForAnExpansion_ExpandsNothing()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		_clock.Advance(TimeSpan.FromSeconds(5));
		coordinator.Tick();

		Assert.AreEqual(4, host.Controller.RowCount);
	}

	[TestMethod]
	public void Tick_AfterTheDragLeft_ExpandsNothing()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles("x"),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		coordinator.HandleDragLeave();
		_clock.Advance(TimeSpan.FromSeconds(5));
		coordinator.Tick();

		Assert.AreEqual(4, host.Controller.RowCount);
	}

	[TestMethod]
	public void TheCoordinator_ServesAnAdapterThroughTheNonGenericContract()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		ITreeListDragCoordinator adapter = coordinator;

		adapter.HandlePress(2, InputModifiers.None);
		SystemDragRequest? request = adapter.StartDrag();
		adapter.HandleDragFinished(TransferEffects.None);

		Assert.IsNotNull(request);
		Assert.AreSame(_hub, adapter.Hub);
		Assert.AreEqual(DropState.Idle, adapter.State);
	}
}
