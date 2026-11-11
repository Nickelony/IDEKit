using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Pins the progress of a call: a handler's reports reach a client that sent a progress token, in order and before the answer.</summary>
/// <remarks>
/// The server sends the notifications in the order of the reports, and the SDK client hands them to its listener on several tasks, so a test reads
/// the order from the progress values and not from the order of arrival.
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

	private static Dictionary<string, object?> Id(string id) => new() { ["id"] = id };

	private static ProgressNotificationValue[] InOrder(IEnumerable<ProgressNotificationValue> notifications) =>
		[.. notifications.OrderBy(value => value.Progress)];

	[TestMethod]
	public async Task RunCommand_AHandlerThatReportsThreeSteps_SendsThreeNotificationsBeforeTheAnswer()
	{
		await using var host = McpTestHost.Start([Steps()]);
		McpClient client = await host.ConnectAsync();
		var received = new RecordingProgress();

		CallToolResult result = await client.CallToolAsync("run_command", Id("test.steps"), received);

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("""{"rooms":[7]}""", result.Text());

		ProgressNotificationValue[] notifications = InOrder(await received.WaitForAsync(3, s_timeout));

		Assert.HasCount(3, notifications);
		Assert.AreSequenceEqual(["Compiling the rooms.", "Compiling the textures.", "Writing the level."], [.. notifications.Select(value => value.Message)]);
		Assert.AreSequenceEqual([25f, 50f, 100f], [.. notifications.Select(value => value.Progress)]);
		Assert.IsTrue(notifications.All(value => value.Total == 100f));
	}

	[TestMethod]
	public async Task QueryCommand_AHandlerThatReportsThreeSteps_SendsThemToo()
	{
		await using var host = McpTestHost.Start([Steps()]);
		McpClient client = await host.ConnectAsync();
		var received = new RecordingProgress();

		await client.CallToolAsync("query_command", Id("test.steps"), received);

		Assert.HasCount(3, await received.WaitForAsync(3, s_timeout));
	}

	[TestMethod]
	public async Task RunCommand_ReportsThatDoNotRise_GoOutWithAValueAboveTheLastOne()
	{
		await using var host = McpTestHost.Start([Status()]);
		McpClient client = await host.ConnectAsync();
		var received = new RecordingProgress();

		await client.CallToolAsync("run_command", Id("test.status"), received);

		ProgressNotificationValue[] notifications = InOrder(await received.WaitForAsync(4, s_timeout));

		Assert.AreSequenceEqual(["First.", "Second.", "Half.", "Still half."], [.. notifications.Select(value => value.Message)]);
		Assert.IsNull(notifications[0].Total, "The total is withheld until a report gives a fraction.");
		Assert.AreEqual(50f, notifications[2].Progress);
		Assert.AreEqual(100f, notifications[3].Total);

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
		McpClient client = await host.ConnectAsync();
		var received = new RecordingProgress();

		Task<CallToolResult> call = client.CallToolAsync("run_command", Id("test.steps"), received).AsTask();

		IReadOnlyList<ProgressNotificationValue> notices = await received.WaitForAsync(1, s_timeout);

		Assert.IsFalse(call.IsCompleted, "The call waits for the person.");
		Assert.Contains("'test.steps'", notices[0].Message!);
		Assert.Contains("90 seconds", notices[0].Message!);

		callback.Answer(true);

		CallToolResult result = await call.WaitAsync(s_timeout);

		Assert.AreNotEqual(true, result.IsError);
		Assert.HasCount(4, await received.WaitForAsync(4, s_timeout));
	}

	[TestMethod]
	public async Task ApprovalGate_WhileACallWaits_RepeatsTheNoticeAtEachIntervalAndStopsWhenTheAnswerArrives()
	{
		var callback = new RecordingApprovalCallback { Hold = true };
		CommandMcpApprovalGate gate = CreateGate(callback, TimeSpan.FromMilliseconds(20));
		var notices = new RecordingCommandProgress();

		Task<CommandMcpApprovalOutcome> asking = gate.RequestAsync(command: Steps(), arguments: null, clientName: "test", progress: notices, cancellationToken: CancellationToken.None);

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
		_ = await gate.RequestAsync(command: Steps(), arguments: null, clientName: "test", progress: notices, cancellationToken: CancellationToken.None);

		Assert.AreEqual(0, notices.Count);
	}

	[TestMethod]
	public async Task ApprovalGate_ACallThatIsCanceledWhileItWaits_StopsItsNotices()
	{
		var callback = new RecordingApprovalCallback { Hold = true };
		CommandMcpApprovalGate gate = CreateGate(callback, TimeSpan.FromMilliseconds(20));

		var notices = new RecordingCommandProgress();
		using var canceled = new CancellationTokenSource();

		Task<CommandMcpApprovalOutcome> asking = gate.RequestAsync(command: Steps(), arguments: null, clientName: "test", progress: notices, cancellationToken: canceled.Token);

		await notices.WaitForAsync(2, s_timeout);
		await canceled.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() => asking);

		int after = notices.Count;
		await Task.Delay(100, TestContext.CancellationToken);

		Assert.AreEqual(after, notices.Count);
	}

	private static CommandMcpApprovalGate CreateGate(RecordingApprovalCallback callback, TimeSpan noticeInterval) =>
		new(options: callback.Options(TimeSpan.FromSeconds(30)), logger: Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, cancellationToken: CancellationToken.None, noticeInterval);
}
