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
					IsDirty = () => Dirty,
					ReportFault = Faults.Add,
					Post = Posted.Add,
					Close = () => Closes++,
				}
			);
	}

	[TestMethod]
	public void Intercept_OfTheFirstClose_CancelsItAndAsksTheQuestion()
	{
		var host = new GateTestHost();
		WindowCloseGate gate = host.CreateGate();

		bool closes = gate.Intercept(WindowCloseReason.Normal);

		Assert.IsFalse(closes);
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
		Assert.IsTrue(gate.Intercept(WindowCloseReason.Normal), "The close that the gate started is let through.");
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

		Assert.IsTrue(gate.Intercept(WindowCloseReason.SessionEnding));
		Assert.AreEqual(0, host.Questions);
		Assert.IsTrue(gate.IsStopped);
	}

	[TestMethod]
	public void Intercept_OfTheEndOfTheSession_WithUnsavedChanges_AsksTheQuestion()
	{
		var host = new GateTestHost { Dirty = true };
		WindowCloseGate gate = host.CreateGate();

		Assert.IsFalse(gate.Intercept(WindowCloseReason.SessionEnding));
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
