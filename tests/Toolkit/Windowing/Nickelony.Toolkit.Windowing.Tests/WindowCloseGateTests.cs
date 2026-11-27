namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>
/// Covers the gate that holds a window open for an asynchronous question and stop: the first close is canceled, the
/// window closes again once the question was agreed, and the end of the session of the system skips the question
/// only when nothing is unsaved.
/// </summary>
[TestClass]
public sealed class WindowCloseGateTests
{
	private sealed class Harness
	{
		public List<Action> Posted { get; } = [];

		public int Closes { get; private set; }

		public int Questions { get; private set; }

		public int Stops { get; private set; }

		public List<Exception> Faults { get; } = [];

		public TaskCompletionSource<bool> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public bool Unsaved { get; set; } = true;

		public Func<Task>? Stop { get; set; }

		public WindowCloseGate CreateGate() =>
			new(
				new WindowCloseGateOptions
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
					HasUnsavedWork = () => Unsaved,
					ReportFault = Faults.Add,
					Post = Posted.Add,
					Close = () => Closes++,
				}
			);
	}

	[TestMethod]
	public void Intercept_OfTheFirstClose_CancelsItAndAsksTheQuestion()
	{
		var harness = new Harness();
		WindowCloseGate gate = harness.CreateGate();

		bool closes = gate.Intercept(WindowCloseReason.Normal);

		Assert.IsFalse(closes);
		Assert.AreEqual(1, harness.Questions);
		Assert.IsTrue(gate.IsClosing);
		Assert.AreEqual(0, harness.Closes);
	}

	[TestMethod]
	public async Task Intercept_OfAClose_WhileTheQuestionIsOpen_AsksItOnce()
	{
		var harness = new Harness();
		WindowCloseGate gate = harness.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		gate.Intercept(WindowCloseReason.Normal);
		harness.Answer.SetResult(false);
		await Task.Yield();

		Assert.AreEqual(1, harness.Questions);
	}

	[TestMethod]
	public async Task Intercept_WhenTheQuestionIsAgreed_StopsThenClosesAfterTheFirstCloseReturned()
	{
		var harness = new Harness();
		WindowCloseGate gate = harness.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		harness.Answer.SetResult(true);
		await WaitForPostAsync(harness);

		Assert.AreEqual(1, harness.Stops);
		Assert.IsTrue(gate.IsStopped);
		Assert.AreEqual(0, harness.Closes, "The final close runs only when the posted action runs.");

		harness.Posted.Single()();

		Assert.AreEqual(1, harness.Closes);
		Assert.IsTrue(gate.Intercept(WindowCloseReason.Normal), "The close that the gate started is let through.");
	}

	[TestMethod]
	public async Task Intercept_WhenTheQuestionIsRefused_KeepsTheWindowAndAsksAgainOnTheNextClose()
	{
		var harness = new Harness();
		WindowCloseGate gate = harness.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);
		harness.Answer.SetResult(false);
		await Task.Delay(20, TestContext.CancellationToken);

		Assert.IsFalse(gate.IsClosing);
		Assert.IsEmpty(harness.Posted);
		Assert.AreEqual(0, harness.Stops);

		gate.Intercept(WindowCloseReason.Normal);

		Assert.AreEqual(2, harness.Questions);
	}

	[TestMethod]
	public async Task ConfirmAsync_WhenTheQuestionThrows_CountsAsARefusalAndReportsTheFault()
	{
		var harness = new Harness();
		WindowCloseGate gate = harness.CreateGate();

		harness.Answer.SetException(new InvalidOperationException("question"));

		Assert.IsFalse(await gate.ConfirmAsync());
		Assert.IsFalse(gate.IsClosing);
		Assert.AreEqual("question", harness.Faults.Single().Message);
	}

	[TestMethod]
	public async Task StopAsync_WhenTheStopThrows_ReportsTheFaultAndCountsAsDone()
	{
		var harness = new Harness { Stop = () => throw new InvalidOperationException("stop") };
		WindowCloseGate gate = harness.CreateGate();

		await gate.StopAsync();

		Assert.IsTrue(gate.IsStopped);
		Assert.AreEqual("stop", harness.Faults.Single().Message);
	}

	[TestMethod]
	public void Intercept_OfTheEndOfTheSession_WithNothingUnsaved_ClosesAtOnceWithoutAQuestion()
	{
		var harness = new Harness { Unsaved = false };
		WindowCloseGate gate = harness.CreateGate();

		Assert.IsTrue(gate.Intercept(WindowCloseReason.SessionEnding));
		Assert.AreEqual(0, harness.Questions);
		Assert.IsTrue(gate.IsStopped);
	}

	[TestMethod]
	public void Intercept_OfTheEndOfTheSession_WithUnsavedWork_AsksTheQuestion()
	{
		var harness = new Harness { Unsaved = true };
		WindowCloseGate gate = harness.CreateGate();

		Assert.IsFalse(gate.Intercept(WindowCloseReason.SessionEnding));
		Assert.AreEqual(1, harness.Questions);
	}

	[TestMethod]
	public async Task ConfirmAsync_WhileAnotherCloseIsUnderWay_Refuses()
	{
		var harness = new Harness();
		WindowCloseGate gate = harness.CreateGate();

		gate.Intercept(WindowCloseReason.Normal);

		Assert.IsFalse(await gate.ConfirmAsync());
		Assert.AreEqual(1, harness.Questions);
	}

	[TestMethod]
	public void Finish_ClosesTheWindow()
	{
		var harness = new Harness();

		harness.CreateGate().Finish();

		Assert.AreEqual(1, harness.Closes);
	}

	[TestMethod]
	public void Constructor_OfNoOptions_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new WindowCloseGate(null!));

	public required TestContext TestContext { get; set; }

	private async Task WaitForPostAsync(Harness harness)
	{
		for (int i = 0; i < 200 && harness.Posted.Count == 0; i++)
			await Task.Delay(5, TestContext.CancellationToken);

		Assert.IsNotEmpty(harness.Posted);
	}
}
