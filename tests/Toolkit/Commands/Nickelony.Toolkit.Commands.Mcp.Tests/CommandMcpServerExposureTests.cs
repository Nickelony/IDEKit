using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the rule that picks the commands an agent reaches: it narrows the catalog of the runner in every tool,
/// and it fails closed.
/// </summary>
[TestClass]
public sealed class CommandMcpServerExposureTests
{
	private const string NotFoundRotate = "NotFound: No command has the id 'rooms.rotate'. Use list_commands to find an id.";

	[TestMethod]
	public async Task EveryTool_ACommandTheRuleRejects_IsNotFoundWithTheTextOfAMissingCommand()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All(), isExposed: descriptor => descriptor.Id != "rooms.rotate");
		McpClient client = await host.ConnectAsync();

		CallToolResult described = await client.CallAsync("describe_command", """{"id":"rooms.rotate"}""");
		CallToolResult run = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");
		CallToolResult listing = await client.CallAsync("list_commands", """{"filter":"rotate"}""");

		Assert.AreEqual(true, described.IsError);
		Assert.AreEqual(NotFoundRotate, described.Text());
		Assert.AreEqual(true, run.IsError);
		Assert.AreEqual(NotFoundRotate, run.Text());
		Assert.AreNotEqual(true, listing.IsError);
		Assert.DoesNotContain("rooms.rotate ", listing.Text());
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.IsEmpty(host.Ran, "A command the rule rejects starts no run.");
	}

	[TestMethod]
	public async Task EveryTool_AMissingCommandAndARejectedOne_AnswerAlikeSoAnAgentCannotProbeForHiddenIds()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), isExposed: descriptor => descriptor.Id != "rooms.rotate");
		McpClient client = await host.ConnectAsync();

		string hiddenDescribe = (await client.CallAsync("describe_command", """{"id":"rooms.rotate"}""")).Text();
		string missingDescribe = (await client.CallAsync("describe_command", """{"id":"rooms.spin"}""")).Text();
		string hiddenRun = (await client.CallAsync("run_command", """{"id":"rooms.rotate"}""")).Text();
		string missingRun = (await client.CallAsync("run_command", """{"id":"rooms.spin"}""")).Text();

		Assert.AreEqual(hiddenDescribe.Replace("rooms.rotate", "rooms.spin", StringComparison.Ordinal), missingDescribe);
		Assert.AreEqual(hiddenRun.Replace("rooms.rotate", "rooms.spin", StringComparison.Ordinal), missingRun);
	}

	[TestMethod]
	public async Task DescribeAndRun_ACommandTheRuleRejects_LogsAWarningAndAMissingOneAnInformation()
	{
		using var logger = new RecordingLogger();

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			isExposed: descriptor => descriptor.Id != "rooms.rotate",
			logger: logger
		);

		McpClient client = await host.ConnectAsync();

		await client.CallAsync("describe_command", """{"id":"rooms.rotate"}""");
		await client.CallAsync("run_command", """{"id":"rooms.rotate"}""");
		await client.CallAsync("run_command", """{"id":"rooms.spin"}""");

		var rejected = logger
			.Entries.Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("rooms.rotate", StringComparison.Ordinal))
			.ToList();

		var missing = logger
			.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Message.Contains("rooms.spin", StringComparison.Ordinal))
			.ToList();

		Assert.HasCount(2, rejected, "Each call that names a rejected command is logged as a warning.");
		Assert.HasCount(1, missing, "A missing command is logged as information.");
	}

	[TestMethod]
	[DataRow("describe_command", """{"id":"probe\ninjected"}""")]
	[DataRow("run_command", """{"id":"probe\ninjected"}""")]
	[DataRow("describe_command", """{"id":"probe injected"}""")]
	[DataRow("run_command", """{"id":"probe\u0007injected"}""")]
	[DataRow("run_command", """{"id":"  "}""")]
	public async Task EveryTool_AnIdWithWhitespaceOrAControlCharacter_IsInvalidArgumentsAndNeitherEchoedNorLogged(string tool, string arguments)
	{
		var commands = new RecordingMcpCommands();
		using var logger = new RecordingLogger();

		await using var host = McpTestHost.Start(commands.All(), logger: logger);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(tool, arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments: ", result.Text());
		Assert.DoesNotContain("probe", result.Text());
		Assert.DoesNotContain("injected", result.Text());
		Assert.IsEmpty(host.Ran, "An invalid id starts no run.");

		Assert.IsFalse(
			logger.Messages.Any(message =>
				message.Contains("probe", StringComparison.Ordinal) || message.Contains("injected", StringComparison.Ordinal)
			),

			"The raw id reaches no log line."
		);
	}

	[TestMethod]
	public async Task ListCommands_AsksTheRuleOncePerCandidateAndNeverForARefusedCommand()
	{
		var asked = new List<string>();

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),

			isExposed: descriptor =>
			{
				lock (asked)
					asked.Add(descriptor.Id);

				return true;
			}
		);

		McpClient client = await host.ConnectAsync();

		await client.CallAsync("list_commands");

		lock (asked)
		{
			Assert.AreEqual(asked.Count, asked.Distinct().Count(), "Each command is asked once per listing.");
			Assert.DoesNotContain("window.settings", asked);
			Assert.DoesNotContain("rooms.rotateClockwise", asked);
			Assert.Contains("rooms.rotate", asked);
		}
	}

	[TestMethod]
	public async Task EveryTool_ARuleThatThrows_FailsClosedAndStartsNoRun()
	{
		var commands = new RecordingMcpCommands();
		using var logger = new RecordingLogger();

		await using var host = McpTestHost.Start(
			commands.All(),
			isExposed: _ => throw new InvalidOperationException("The permissions table is gone."),
			logger: logger
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult listing = await client.CallAsync("list_commands");
		CallToolResult described = await client.CallAsync("describe_command", """{"id":"rooms.rotate"}""");
		CallToolResult run = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		foreach (CallToolResult result in new[] { listing, described, run })
		{
			Assert.AreEqual(true, result.IsError);
			Assert.StartsWith("Failed: The permissions table is gone.", result.Text());
		}

		Assert.AreEqual(0, commands.RotateRuns);
		Assert.IsEmpty(host.Ran, "A rule that throws exposes nothing and starts no run.");
		Assert.IsTrue(logger.Entries.Any(entry => entry.Level == LogLevel.Error));
	}

	[TestMethod]
	public async Task EveryTool_ARuleThatAcceptsAnInteractiveCommandOrAPreset_StillGetsARefusal()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All(), isExposed: _ => true);
		McpClient client = await host.ConnectAsync();

		CallToolResult interactive = await client.CallAsync("run_command", """{"id":"window.settings"}""");
		CallToolResult preset = await client.CallAsync("describe_command", """{"id":"rooms.rotateClockwise"}""");

		string listing = (await client.CallAsync("list_commands")).Text();

		Assert.StartsWith("Refused: The command 'window.settings' is interactive", interactive.Text());
		Assert.StartsWith("Refused: The command 'rooms.rotateClockwise' is a preset", preset.Text());
		Assert.DoesNotContain("window.settings", listing);
		Assert.DoesNotContain("rooms.rotateClockwise", listing);
		Assert.AreEqual(0, commands.InteractiveRuns);
	}

	[TestMethod]
	public async Task EveryTool_ARuleThatRejectsAnInteractiveCommand_AnswersNotFoundAndNotARefusal()
	{
		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			isExposed: descriptor => descriptor.Kind != CommandKind.Interactive
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"window.settings"}""");

		Assert.AreEqual("NotFound: No command has the id 'window.settings'. Use list_commands to find an id.", result.Text());
	}

	[TestMethod]
	public async Task ListCommands_ARuleThatRejectsEveryCommand_SaysNoCommandIsAvailable()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), isExposed: _ => false);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("No command is available to an agent.", (await client.CallAsync("list_commands")).Text());
	}

	[TestMethod]
	public async Task TheRule_SeesTheCatalogOfTheRunnerAsItChanges()
	{
		var first = CommandDescriptor.Create<int>("first.query", CommandKind.Query, (_, _) => Task.FromResult(0));
		var late = CommandDescriptor.Create<int>("late.query", CommandKind.Query, (_, _) => Task.FromResult(1));
		var catalog = new FakeGrowingCatalog(first);

		await using var host = McpTestHost.Start([], isExposed: descriptor => descriptor.Id != "hidden.query", catalog: catalog);
		McpClient client = await host.ConnectAsync();

		catalog.Add(late);
		catalog.Add(CommandDescriptor.Create<int>("hidden.query", CommandKind.Query, (_, _) => Task.FromResult(2)));

		string text = (await client.CallAsync("list_commands")).Text();

		Assert.StartsWith("Showing 1-2 of 2 commands.", text);
		Assert.Contains("late.query", text);
		Assert.DoesNotContain("hidden.query", text);
	}

	[TestMethod]
	public async Task ServerInstructions_ComeFromTheOptions()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), instructions: "Room ids start at 1.");
		McpClient client = await host.ConnectAsync();

		Assert.IsNotNull(client.ServerInstructions);
		Assert.Contains("Room ids start at 1.", client.ServerInstructions);
	}

	[TestMethod]
	public void Options_TheDefaultCarriesNoInstructions()
	{
		Assert.IsNull(CommandMcpServerOptions.Default.Instructions);
		Assert.AreEqual(3 * 1024 * 1024, CommandMcpServerOptions.Default.MaxAttachmentBytes);
		Assert.AreEqual("Room ids start at 1.", new CommandMcpServerOptions { Instructions = "Room ids start at 1." }.Instructions);
	}
}
