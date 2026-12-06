namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>
/// Covers the gate that holds a window open for an asynchronous question and stop: the first close is canceled, the
/// window closes again once the question was agreed, and the end of the session of the system skips the question
/// only when nothing is unsaved.
/// </summary>
[TestClass]
public sealed class WindowCloseGateTests
{
	private sealed class GateTestHost
	{
		public List<Action> Posted { get; } = [];

		public int Closes { get; private set; }

		public int Questions { get; private set; }

		public int Stops { get; private set; }

		public List<Exception> Faults { get; } = [];

		public TaskCompletionSource<bool> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public bool Dirty { get; set; } = true;

		public Func<bool>? DirtyHook { get; set; }

		public Action<Action>? PostHook { get; set; }

		public Action? CloseHook { get; set; }

		public Func<Task>? Stop { get; set; }

		public WindowCloseGate CreateGate() =>
			new(
				new WindowCloseGateHooks
				{
					ConfirmAsync = () =>
					{
						Questions++;

						return Answer.Task;
					},
					StopAsync =
						Stop
						?? (() =>
						{
							Stops++;

							return Task.CompletedTask;
						}),
					IsDirty = DirtyHook ?? (() => Dirty),
					ReportFault = Faults.Add,
					Post = PostHook ?? Posted.Add,
					Close = CloseHook ?? (() => Closes++),
				}
			);
	}

	[TestMethod]
	public void Intercept_OfTheFirstClose_CancelsItAndAsksTheQuestion()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		bool intercepted = gate.Intercept(WindowCloseReason.Normal);

		Assert.IsTrue(intercepted);
		Assert.AreEqual(1, host.Questions);
		Assert.IsTrue(gate.IsClosing);
		Assert.AreEqual(0, host.Closes);
	}

	[TestMethod]
	public async Task Intercept_OfAClose_WhileTheQuestionIsOpen_AsksItOnce()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		gate.Intercept(WindowCloseReason.Normal);
		host.Answer.SetResult(false);
		await Task.Yield();

		Assert.AreEqual(1, host.Questions);
	}

	[TestMethod]
	public async Task Intercept_WhenTheQuestionIsAgreed_StopsThenClosesAfterTheFirstCloseReturned()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		host.Answer.SetResult(true);
		await WaitForPostAsync(host);

		Assert.AreEqual(1, host.Stops);
		Assert.IsTrue(gate.IsStopped);
		Assert.AreEqual(0, host.Closes, "The final close runs only when the posted action runs.");

		host.Posted.Single()();

		Assert.AreEqual(1, host.Closes);
		Assert.IsFalse(gate.Intercept(WindowCloseReason.Normal), "The close that the gate started is let through.");
	}

	[TestMethod]
	public async Task Intercept_WhenTheQuestionIsRefused_KeepsTheWindowAndAsksAgainOnTheNextClose()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		host.Answer.SetResult(false);
		await Task.Delay(20, TestContext.CancellationToken);

		Assert.IsFalse(gate.IsClosing);
		Assert.IsEmpty(host.Posted);
		Assert.AreEqual(0, host.Stops);

		gate.Intercept(WindowCloseReason.Normal);

		Assert.AreEqual(2, host.Questions);
	}

	[TestMethod]
	public async Task ConfirmAsync_WhenTheQuestionThrows_CountsAsARefusalAndReportsTheFault()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		host.Answer.SetException(new InvalidOperationException("question"));

		Assert.IsFalse(await gate.ConfirmAsync());
		Assert.IsFalse(gate.IsClosing);
		Assert.AreEqual("question", host.Faults.Single().Message);
	}

	[TestMethod]
	public async Task StopAsync_WhenTheStopThrows_ReportsTheFaultAndCountsAsDone()
	{
		var host = new GateTestHost { Stop = () => throw new InvalidOperationException("stop") };
		WindowCloseGate gate = host.CreateGate();

		await gate.StopAsync();

		Assert.IsTrue(gate.IsStopped);
		Assert.AreEqual("stop", host.Faults.Single().Message);
	}

	[TestMethod]
	public void Intercept_OfTheEndOfTheSession_WithNothingUnsaved_ClosesAtOnceWithoutAQuestion()
	{
		var host = new GateTestHost { Dirty = false };
		WindowCloseGate gate = host.CreateGate();

		Assert.IsFalse(gate.Intercept(WindowCloseReason.SessionEnding), "The window closes now.");
		Assert.AreEqual(0, host.Questions);
		Assert.IsFalse(gate.IsStopped, "A session end that skipped the question does not latch the gate.");
		Assert.IsFalse(gate.IsClosing);
	}

	[TestMethod]
	public void Intercept_OfTheCloseThatTheEndOfTheSessionRaises_WhileNothingIsUnsaved_LetsItThrough()
	{
		var host = new GateTestHost { Dirty = false };
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.SessionEnding);

		Assert.IsFalse(gate.Intercept(WindowCloseReason.Normal));
		Assert.IsFalse(gate.Intercept(WindowCloseReason.Normal));
		Assert.AreEqual(0, host.Questions);
	}

	[TestMethod]
	public void Intercept_OfALaterClose_AfterAnEndOfTheSessionThatAnotherHandlerCanceled_AsksWhenTheWindowTurnedDirty()
	{
		var host = new GateTestHost { Dirty = false };
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.SessionEnding);

		host.Dirty = true;

		Assert.IsTrue(gate.Intercept(WindowCloseReason.Normal));
		Assert.AreEqual(1, host.Questions);
		Assert.IsTrue(gate.IsClosing);
	}

	[TestMethod]
	public void Intercept_OfTheCloseOfANormalReason_WithNothingUnsaved_StillAsks()
	{
		var host = new GateTestHost { Dirty = false };
		WindowCloseGate gate = host.CreateGate();

		Assert.IsTrue(gate.Intercept(WindowCloseReason.Normal));
		Assert.AreEqual(1, host.Questions);
	}

	[TestMethod]
	public void Intercept_WhenTheDirtyHookThrows_CountsAsDirtyAndReportsTheFault()
	{
		var host = new GateTestHost { DirtyHook = () => throw new InvalidOperationException("dirty") };
		WindowCloseGate gate = host.CreateGate();

		Assert.IsTrue(gate.Intercept(WindowCloseReason.SessionEnding));
		Assert.AreEqual(1, host.Questions);
		Assert.AreEqual("dirty", host.Faults.Single().Message);
	}

	[TestMethod]
	public async Task Intercept_WhenThePostOfTheFinalCloseThrows_ReportsTheFaultAndLeavesNoUnobservedTask()
	{
		var host = new GateTestHost { PostHook = _ => throw new InvalidOperationException("post") };
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		host.Answer.SetResult(true);

		for (int i = 0; i < 200 && host.Faults.Count == 0; i++)
			await Task.Delay(5, TestContext.CancellationToken);

		Assert.AreEqual("post", host.Faults.Single().Message);
		Assert.AreEqual(0, host.Closes);
	}

	[TestMethod]
	public async Task Intercept_WhenTheCloseHookThrowsInThePostedFinalClose_ReportsTheFault()
	{
		var host = new GateTestHost { CloseHook = () => throw new InvalidOperationException("close") };
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		host.Answer.SetResult(true);
		await WaitForPostAsync(host);

		host.Posted.Single()();

		Assert.AreEqual("close", host.Faults.Single().Message);
		Assert.ThrowsExactly<InvalidOperationException>(gate.Finish, "A host that calls Finish itself still sees the failure.");
	}

	[TestMethod]
	public async Task ConfirmAsync_WhenAgreed_LeavesTheGateBusyAndCancelsEveryLaterCloseUntilTheStopRan()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		host.Answer.SetResult(true);

		Assert.IsTrue(await gate.ConfirmAsync());
		Assert.IsTrue(gate.IsClosing);
		Assert.IsTrue(gate.Intercept(WindowCloseReason.Normal));
		Assert.AreEqual(1, host.Questions, "The busy gate asks nothing more.");

		await gate.StopAsync();

		Assert.IsFalse(gate.Intercept(WindowCloseReason.Normal));
	}

	[TestMethod]
	public void Intercept_OfTheEndOfTheSession_WithUnsavedChanges_AsksTheQuestion()
	{
		var host = new GateTestHost { Dirty = true };
		WindowCloseGate gate = host.CreateGate();

		Assert.IsTrue(gate.Intercept(WindowCloseReason.SessionEnding));
		Assert.AreEqual(1, host.Questions);
	}

	[TestMethod]
	public async Task ConfirmAsync_WhileAnotherCloseIsUnderWay_Refuses()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);

		Assert.IsFalse(await gate.ConfirmAsync());
		Assert.AreEqual(1, host.Questions);
	}

	[TestMethod]
	public void Finish_ClosesTheWindow()
	{
		var host = new GateTestHost();

		host.CreateGate().Finish();

		Assert.AreEqual(1, host.Closes);
	}

	[TestMethod]
	public void Constructor_OfNoHooks_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new WindowCloseGate(null!));

	public required TestContext TestContext { get; set; }

	private async Task WaitForPostAsync(GateTestHost host)
	{
		for (int i = 0; i < 200 && host.Posted.Count == 0; i++)
			await Task.Delay(5, TestContext.CancellationToken);

		Assert.IsNotEmpty(host.Posted);
	}
}
