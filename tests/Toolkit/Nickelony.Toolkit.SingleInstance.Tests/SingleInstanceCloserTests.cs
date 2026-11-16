namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Covers the request to close with two executables of one install, which a host asks before it replaces the files
/// they run from.
/// </summary>
[TestClass]
public sealed class SingleInstanceCloserTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static SingleInstanceCloseRequest Request(params string[] appNames)
	{
		return new()
		{
			AppNames = appNames,
			Reason = "Updating to 2.1",
			AnswerTimeout = TimeSpan.FromSeconds(20),
			ExitTimeout = TimeSpan.FromSeconds(20),
		};
	}

	[TestMethod]
	public async Task RequestAsync_OfTwoExecutablesThatAgree_ClosesBothAndLetsTheHostProceed()
	{
		string editor = FakeApplicationProcess.NewAppName();
		string ide = FakeApplicationProcess.NewAppName();

		using FakeApplicationProcess editorProcess = await FakeApplicationProcess.StartAsync(editor, Token);
		using FakeApplicationProcess ideProcess = await FakeApplicationProcess.StartAsync(ide, Token);

		SingleInstanceCloseResult result = await SingleInstanceCloser.RequestAsync(Request(editor, ide), Token);

		Assert.IsTrue(result.CanProceed, string.Join(", ", result.Answers));

		Assert.AreSequenceEqual(
			[SingleInstanceCloseOutcome.Closed, SingleInstanceCloseOutcome.Closed],
			[.. result.Answers.Select(answer => answer.Outcome)]
		);

		Assert.IsTrue(editorProcess.WaitForExit(TimeSpan.FromSeconds(20)));
		Assert.IsTrue(ideProcess.WaitForExit(TimeSpan.FromSeconds(20)));
	}

	[TestMethod]
	public async Task RequestAsync_WhenOneExecutableKeepsUnsavedWork_RefusesTheApplyAndNamesTheDocument()
	{
		string editor = FakeApplicationProcess.NewAppName();
		string ide = FakeApplicationProcess.NewAppName();

		using FakeApplicationProcess editorProcess = await FakeApplicationProcess.StartAsync(editor, Token, "--unsaved", "level.prj2");
		using FakeApplicationProcess ideProcess = await FakeApplicationProcess.StartAsync(ide, Token);

		SingleInstanceCloseResult result = await SingleInstanceCloser.RequestAsync(Request(editor, ide), Token);

		Assert.IsFalse(result.CanProceed);
		SingleInstanceCloseAnswer refusal = result.Refusals.Single();

		Assert.AreEqual(editor, refusal.AppName);
		Assert.AreEqual("level.prj2 has unsaved work", refusal.Reason);

		Assert.AreEqual(
			SingleInstanceCloseOutcome.Closed,
			result.Answers.Single(answer => answer.AppName == ide).Outcome,
			"The other executable still closes."
		);

		Assert.IsTrue(editorProcess.IsRunning, "The refusing application keeps running with its work.");

		Assert.AreSequenceEqual([editor], [.. result.StillOpen.Select(answer => answer.AppName)]);
	}

	[TestMethod]
	public async Task RequestAsync_PassesTheReasonOfTheRequestToTheApplication()
	{
		string editor = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess editorProcess = await FakeApplicationProcess.StartAsync(editor, Token, "--unsaved", "a.prj2");

		await SingleInstanceCloser.RequestAsync(Request(editor), Token);

		Assert.AreEqual("asked: Updating to 2.1", await editorProcess.ReadLineAsync(Token));
	}

	[TestMethod]
	public async Task RequestAsync_OfAnApplicationThatIsNotRunning_ReportsNotRunningAndLetsTheHostProceed()
	{
		SingleInstanceCloseResult result = await SingleInstanceCloser.RequestAsync(Request(FakeApplicationProcess.NewAppName()), Token);

		Assert.IsTrue(result.CanProceed);
		Assert.AreEqual(SingleInstanceCloseOutcome.NotRunning, result.Answers.Single().Outcome);
	}

	[TestMethod]
	public async Task RequestAsync_OfAnApplicationThatListensForNoRequest_ReportsUnreachable()
	{
		string name = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--no-handler");

		SingleInstanceCloseResult result = await SingleInstanceCloser.RequestAsync(Request(name), Token);

		Assert.IsFalse(result.CanProceed);
		Assert.AreEqual(SingleInstanceCloseOutcome.Unreachable, result.Answers.Single().Outcome);
		Assert.IsTrue(process.IsRunning);
	}

	[TestMethod]
	public async Task RequestAsync_OfAnApplicationThatAgreesAndStaysOpen_ReportsStillRunning()
	{
		string name = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--stay");

		SingleInstanceCloseResult result = await SingleInstanceCloser.RequestAsync(
			Request(name) with
			{
				ExitTimeout = TimeSpan.FromMilliseconds(500),
			},

			Token
		);

		Assert.IsFalse(result.CanProceed);
		Assert.AreEqual(SingleInstanceCloseOutcome.StillRunning, result.Answers.Single().Outcome);
	}

	[TestMethod]
	public async Task RequestAsync_OfAnApplicationThatNeverAnswers_ReportsUnanswered()
	{
		string name = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--hang");

		SingleInstanceCloseResult result = await SingleInstanceCloser.RequestAsync(
			Request(name) with
			{
				AnswerTimeout = TimeSpan.FromMilliseconds(500),
			},

			Token
		);

		Assert.AreEqual(SingleInstanceCloseOutcome.Unanswered, result.Answers.Single().Outcome);
		Assert.IsTrue(process.IsRunning);
	}

	[TestMethod]
	public async Task RequestAsync_WithATokenCanceledWhileTheUserDecides_ReportsCanceled()
	{
		string name = FakeApplicationProcess.NewAppName();

		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--hang");
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task<SingleInstanceCloseResult> pending = SingleInstanceCloser.RequestAsync(Request(name), cancellation.Token);

		await Task.Delay(500, Token);
		await cancellation.CancelAsync();

		Assert.AreEqual(SingleInstanceCloseOutcome.Canceled, (await pending).Answers.Single().Outcome);
	}
}
