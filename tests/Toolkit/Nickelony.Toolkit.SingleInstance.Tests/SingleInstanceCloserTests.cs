using System.IO.Pipes;
using System.Runtime.Versioning;
using Nickelony.Toolkit.UserPipes;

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
	public async Task CloseAsync_OfTwoExecutablesThatAgree_ClosesBothAndLetsTheHostProceed()
	{
		string editor = FakeApplicationProcess.NewAppName();
		string ide = FakeApplicationProcess.NewAppName();

		using FakeApplicationProcess editorProcess = await FakeApplicationProcess.StartAsync(editor, Token);
		using FakeApplicationProcess ideProcess = await FakeApplicationProcess.StartAsync(ide, Token);

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(editor, ide), Token);

		Assert.IsTrue(result.CanProceed, string.Join(", ", result.Answers));

		Assert.AreSequenceEqual(
			[SingleInstanceCloseOutcome.Closed, SingleInstanceCloseOutcome.Closed],
			[.. result.Answers.Select(answer => answer.Outcome)]
		);

		Assert.IsTrue(editorProcess.WaitForExit(TimeSpan.FromSeconds(20)));
		Assert.IsTrue(ideProcess.WaitForExit(TimeSpan.FromSeconds(20)));
	}

	[TestMethod]
	public async Task CloseAsync_WhenOneExecutableKeepsUnsavedWork_RefusesTheApplyAndNamesTheDocument()
	{
		string editor = FakeApplicationProcess.NewAppName();
		string ide = FakeApplicationProcess.NewAppName();

		using FakeApplicationProcess editorProcess = await FakeApplicationProcess.StartAsync(editor, Token, "--unsaved", "level.prj2");
		using FakeApplicationProcess ideProcess = await FakeApplicationProcess.StartAsync(ide, Token);

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(editor, ide), Token);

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
	public async Task CloseAsync_PassesTheReasonOfTheRequestToTheApplication()
	{
		string editor = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess editorProcess = await FakeApplicationProcess.StartAsync(editor, Token, "--unsaved", "a.prj2");

		await SingleInstanceCloser.CloseAsync(Request(editor), Token);

		Assert.AreEqual("asked: Updating to 2.1", await editorProcess.ReadLineAsync(Token));
	}

	[TestMethod]
	public async Task CloseAsync_OfAnApplicationThatIsNotRunning_ReportsNotRunningAndLetsTheHostProceed()
	{
		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(FakeApplicationProcess.NewAppName()), Token);

		Assert.IsTrue(result.CanProceed);
		Assert.AreEqual(SingleInstanceCloseOutcome.NotRunning, result.Answers.Single().Outcome);
	}

	[TestMethod]
	public async Task CloseAsync_OfAnApplicationThatListensForNoRequest_ReportsUnreachable()
	{
		string name = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--no-handler");

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(name), Token);

		Assert.IsFalse(result.CanProceed);
		Assert.AreEqual(SingleInstanceCloseOutcome.Unreachable, result.Answers.Single().Outcome);
		Assert.IsTrue(process.IsRunning);
	}

	[TestMethod]
	public async Task CloseAsync_WhenTheLockFileOfOneNameCannotBeProbed_AnswersFailedForThatNameAndStillAnswersTheOthers()
	{
		string blockedName = FakeApplicationProcess.NewAppName();
		string freeName = FakeApplicationProcess.NewAppName();

		using var blocked = new FakeForeignLockFile(blockedName);

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(blockedName, freeName), Token);

		Assert.HasCount(2, result.Answers);
		Assert.AreEqual(SingleInstanceCloseOutcome.Failed, result.Answers[0].Outcome);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(result.Answers[0].Exception);
		Assert.AreEqual(SingleInstanceCloseOutcome.NotRunning, result.Answers[1].Outcome);
		Assert.IsFalse(result.CanProceed);
	}

	[TestMethod]
	public async Task WaitForExitAsync_WhenTheLockFileCannotBeProbed_AnswersFailedWithTheException()
	{
		var denied = new UnauthorizedAccessException("The lock file belongs to another user.");

		SingleInstanceCloseAnswer answer = await SingleInstanceCloser.WaitForExitAsync(
			"app",
			TimeSpan.FromSeconds(5),
			isHeld: _ => throw denied,
			Token
		);

		Assert.AreEqual(SingleInstanceCloseOutcome.Failed, answer.Outcome);
		Assert.AreSame(denied, answer.Exception);
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task CloseAsync_WhenAProcessOfLowIntegrityServesTheClosePipe_FailsAndNeverWritesTheRequest()
	{
		string name = FakeApplicationProcess.NewAppName();

		// The application runs, so its name is held, but a process of low integrity of the same user serves the pipe that takes the request.
		SingleInstanceGate gate = TestGates.Acquire(name);

		using (gate)
		{
			await using NamedPipeServerStream squatter = FakeLowIntegrityServer.Serve(SingleInstanceGate.ClosePipeNameOf(name));

			Task<int> written = FakeLowIntegrityServer.CountWhatTheClientWritesAsync(squatter, Token);

			SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(name), Token);

			// The closer hung up before it wrote the request, so the squatter reads the end of the stream.
			Assert.AreEqual(0, await written, "The squatter read bytes of the request.");

			SingleInstanceCloseAnswer answer = result.Answers.Single();

			Assert.AreEqual(SingleInstanceCloseOutcome.Failed, answer.Outcome);
			Assert.IsInstanceOfType<UnauthorizedAccessException>(answer.Exception);
		}
	}

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task CloseAsync_WhenTheServerOfTheClosePipeHangsUpAtOnce_FailsInsteadOfFaulting_EverySingleTime()
	{
		// The label of the pipe cannot be read once the server hung up, or the pipe is gone while the closer still connects, and which of the
		// two happens is a matter of timing, so the closer asks several times.
		for (int round = 0; round < 100; round++)
		{
			string name = FakeApplicationProcess.NewAppName();

			SingleInstanceGate gate = TestGates.Acquire(name);

			using (gate)
			{
				await using NamedPipeServerStream server = UserPipeOperations.CreateServer(SingleInstanceGate.ClosePipeNameOf(name), isFirstInstance: true);

				Task hangingUp = Task.Run(
					async () =>
					{
						await server.WaitForConnectionAsync(Token);
						server.Disconnect();
					},

					Token
				);

				SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(name), Token);

				await hangingUp;

				Assert.AreEqual(SingleInstanceCloseOutcome.Failed, result.Answers.Single().Outcome, $"Round {round}.");
			}
		}
	}

	[TestMethod]
	public async Task CloseAsync_OfAnApplicationThatAgreesAndStaysOpen_ReportsStillRunning()
	{
		string name = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--stay");

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(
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
	public async Task CloseAsync_OfAnApplicationThatNeverAnswers_ReportsUnanswered()
	{
		string name = FakeApplicationProcess.NewAppName();
		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--hang");

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(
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
	public async Task CloseAsync_WithATokenCanceledWhileTheUserDecides_ReportsCanceled()
	{
		string name = FakeApplicationProcess.NewAppName();

		using FakeApplicationProcess process = await FakeApplicationProcess.StartAsync(name, Token, "--hang");
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task<SingleInstanceCloseResult> pending = SingleInstanceCloser.CloseAsync(Request(name), cancellation.Token);

		await Task.Delay(500, Token);
		await cancellation.CancelAsync();

		Assert.AreEqual(SingleInstanceCloseOutcome.Canceled, (await pending).Answers.Single().Outcome);
	}
}
