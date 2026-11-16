using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the progress of a call: a handler's reports reach a client that sent a progress token,
/// in order and before the answer.
/// </summary>
/// <remarks>
/// The tests read the lines of the pipe in the order they arrive. The SDK client handles each incoming
/// message on a task of its own and drops a progress notification whose task runs after the answer completed the call,
/// so it cannot pin the order or the arrival.
/// </remarks>
[TestClass]
public sealed class CommandMcpServerProgressTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	public required TestContext TestContext { get; set; }

	private static CommandDescriptor Steps()
	{
		return CommandDescriptor.Create<RecordingMcpCommands.RoomList>(
			"test.steps",
			CommandKind.Query,

			(context, _) =>
			{
				context.Report(0.25, "Compiling the rooms.");
				context.Report(0.5, "Compiling the textures.");
				context.Report(1, "Writing the level.");

				return Task.FromResult(new RecordingMcpCommands.RoomList([7]));
			}
		);
	}

	private static CommandDescriptor Status()
	{
		return CommandDescriptor.Create<RecordingMcpCommands.RoomList>(
			"test.status",
			CommandKind.Action,

			(context, _) =>
			{
				context.Report(null, "First.");
				context.Report(null, "Second.");
				context.Report(0.5, "Half.");
				context.Report(0.5, "Still half.");

				return Task.FromResult(new RecordingMcpCommands.RoomList([8]));
			}
		);
	}

	private static CommandDescriptor PastTheEnd()
	{
		return CommandDescriptor.Create<RecordingMcpCommands.RoomList>(
			"test.pastTheEnd",
			CommandKind.Action,

			(context, _) =>
			{
				context.Report(1.7, "More than all.");
				context.Report(1, "All again.");
				context.Report(null, "Status at the end.");

				return Task.FromResult(new RecordingMcpCommands.RoomList([9]));
			}
		);
	}

	private static async Task<FakeRawMcpClient.ProgressMessage[]> ReadProgressAsync(FakeRawMcpClient session, int count)
	{
		var messages = new List<FakeRawMcpClient.ProgressMessage>();

		for (int index = 0; index < count; index++)
			messages.Add(await session.ReadProgressAsync());

		return [.. messages];
	}

	[TestMethod]
	public async Task RunCommand_AHandlerThatReportsThreeSteps_SendsThreeNotificationsBeforeTheAnswer()
	{
		await using var host = McpTestHost.Start([Steps()]);
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendCallWithProgressAsync(requestId: 2, "run_command", "test.steps");

		FakeRawMcpClient.ProgressMessage[] notifications = await ReadProgressAsync(session, 3);
		FakeRawMcpClient.AnswerMessage answer = await session.ReadAnswerAsync(requestId: 2);

		Assert.AreEqual("""{"rooms":[7]}""", answer.Text);
		Assert.IsFalse(answer.IsError);

		Assert.AreSequenceEqual(
			["Compiling the rooms.", "Compiling the textures.", "Writing the level."],
			[.. notifications.Select(value => value.Message)]
		);

		Assert.AreSequenceEqual([25f, 50f, 100f], [.. notifications.Select(value => value.Progress)]);
		Assert.IsTrue(notifications.All(value => value.Total == 100f));
	}

	[TestMethod]
	public async Task QueryCommand_AHandlerThatReportsThreeSteps_SendsThemToo()
	{
		await using var host = McpTestHost.Start([Steps()]);
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendCallWithProgressAsync(requestId: 2, "query_command", "test.steps");

		Assert.HasCount(3, await ReadProgressAsync(session, 3));

		_ = await session.ReadAnswerAsync(requestId: 2);
	}

	[TestMethod]
	public async Task RunCommand_ReportsThatDoNotRise_GoOutWithAValueAboveTheLastOne()
	{
		await using var host = McpTestHost.Start([Status()]);
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendCallWithProgressAsync(requestId: 2, "run_command", "test.status");

		FakeRawMcpClient.ProgressMessage[] notifications = await ReadProgressAsync(session, 4);

		_ = await session.ReadAnswerAsync(requestId: 2);

		Assert.AreSequenceEqual(["First.", "Second.", "Half.", "Still half."], [.. notifications.Select(value => value.Message)]);
		Assert.IsNull(notifications[0].Total, "The total is withheld until a report gives a fraction.");
		Assert.AreEqual(50f, notifications[2].Progress);
		Assert.AreEqual(100f, notifications[3].Total);

		for (int index = 1; index < notifications.Length; index++)
			Assert.IsGreaterThan(notifications[index - 1].Progress, notifications[index].Progress);
	}

	[TestMethod]
	public async Task RunCommand_ReportsPastTheEnd_NeverSendAProgressAboveTheTotal()
	{
		await using var host = McpTestHost.Start([PastTheEnd()]);
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendCallWithProgressAsync(requestId: 2, "run_command", "test.pastTheEnd");

		FakeRawMcpClient.ProgressMessage[] notifications = await ReadProgressAsync(session, 3);

		_ = await session.ReadAnswerAsync(requestId: 2);

		Assert.AreEqual(100f, notifications[0].Progress, "A fraction above 1 is clamped to the whole.");

		foreach (FakeRawMcpClient.ProgressMessage notification in notifications)
			Assert.IsLessThanOrEqualTo(notification.Total!.Value, notification.Progress);

		for (int index = 1; index < notifications.Length; index++)
			Assert.IsGreaterThan(notifications[index - 1].Progress, notifications[index].Progress);
	}

	[TestMethod]
	public async Task RunCommand_WithoutAProgressToken_StillAnswers()
	{
		await using var host = McpTestHost.Start([Steps()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"test.steps"}""");

		Assert.AreEqual("""{"rooms":[7]}""", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_WhileAnApprovalWaits_SendsANoticeAtOnceThatNamesTheCommandAndTheBound()
	{
		var callback = new RecordingApprovalCallback { Hold = true };

		await using var host = McpTestHost.Start([Steps()], serverOptions: callback.Options(TimeSpan.FromSeconds(90)));
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendCallWithProgressAsync(requestId: 2, "run_command", "test.steps");

		FakeRawMcpClient.ProgressMessage notice = await session.ReadProgressAsync();

		Assert.Contains("'test.steps'", notice.Message!);
		Assert.Contains("90 seconds", notice.Message!);

		callback.Answer(true);

		Assert.HasCount(3, await ReadProgressAsync(session, 3), "The steps follow the answer of the person.");

		FakeRawMcpClient.AnswerMessage answer = await session.ReadAnswerAsync(requestId: 2);

		Assert.IsFalse(answer.IsError);
	}

	[TestMethod]
	public async Task ApprovalGate_WhileACallWaits_RepeatsTheNoticeAtEachIntervalAndStopsWhenTheAnswerArrives()
	{
		var callback = new RecordingApprovalCallback { Hold = true };
		CommandMcpApprovalGate gate = CreateGate(callback, TimeSpan.FromMilliseconds(20));
		var notices = new RecordingCommandProgress();

		Task<CommandMcpApprovalOutcome> asking = gate.RequestAsync(
			command: Steps(),
			arguments: null,
			clientName: "test",
			progress: notices,
			cancellationToken: CancellationToken.None
		);

		await notices.WaitForAsync(3, s_timeout);
		callback.Answer(true);

		Assert.AreEqual(CommandMcpApprovalOutcome.Allowed, await asking.WaitAsync(s_timeout));

		int after = notices.Count;
		await Task.Delay(100, TestContext.CancellationToken);

		Assert.AreEqual(after, notices.Count, "No notice follows the answer.");
		Assert.IsTrue(notices.Messages.All(message => message.Contains("'test.steps'", StringComparison.Ordinal)));
	}

	[TestMethod]
	public async Task ApprovalGate_ACommandThatIsAlreadyAllowed_SendsNoNotice()
	{
		CommandMcpApprovalGate gate = CreateGate(new RecordingApprovalCallback(), TimeSpan.FromMilliseconds(20));
		var notices = new RecordingCommandProgress();

		_ = await gate.RequestAsync(command: Steps(), arguments: null, clientName: "test", progress: null, cancellationToken: CancellationToken.None);

		_ = await gate.RequestAsync(
			command: Steps(),
			arguments: null,
			clientName: "test",
			progress: notices,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(0, notices.Count);
	}

	[TestMethod]
	public async Task ApprovalGate_ACallThatIsCanceledWhileItWaits_StopsItsNotices()
	{
		var callback = new RecordingApprovalCallback { Hold = true };
		CommandMcpApprovalGate gate = CreateGate(callback, TimeSpan.FromMilliseconds(20));

		var notices = new RecordingCommandProgress();
		using var canceled = new CancellationTokenSource();

		Task<CommandMcpApprovalOutcome> asking = gate.RequestAsync(
			command: Steps(),
			arguments: null,
			clientName: "test",
			progress: notices,
			cancellationToken: canceled.Token
		);

		await notices.WaitForAsync(2, s_timeout);
		await canceled.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() => asking);

		int after = notices.Count;
		await Task.Delay(100, TestContext.CancellationToken);

		Assert.AreEqual(after, notices.Count);
	}

	private static CommandMcpApprovalGate CreateGate(RecordingApprovalCallback callback, TimeSpan noticeInterval)
	{
		return new(
			options: callback.Options(TimeSpan.FromSeconds(30)),
			logger: Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
			turn: new SemaphoreSlim(1, 1),
			cancellationToken: CancellationToken.None,
			noticeInterval: noticeInterval
		);
	}
}
