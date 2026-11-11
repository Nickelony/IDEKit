using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpServerListingTests
{
	[TestMethod]
	public async Task ListTools_OffersTheListDescribeRunAndQueryTools()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		ListToolsResult tools = await client.ListToolsAsync(new ListToolsRequestParams());

		Assert.AreSequenceEqual(
			["list_commands", "describe_command", "run_command", "query_command"],
			[.. tools.Tools.Select(tool => tool.Name)],
			SequenceOrder.InAnyOrder
		);

		Tool run = tools.Tools.Single(tool => tool.Name == "run_command");

		Assert.AreEqual("id", run.InputSchema.GetProperty("required")[0].GetString());
		Assert.AreEqual(false, run.Annotations?.ReadOnlyHint);
		Assert.AreEqual(true, tools.Tools.Single(tool => tool.Name == "list_commands").Annotations?.ReadOnlyHint);
	}

	[TestMethod]
	public async Task ServerInstructions_HoldTheWorkflowAndTheTextOfTheHost()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), instructions: "Coordinates are in sectors.");
		McpClient client = await host.ConnectAsync();

		Assert.IsNotNull(client.ServerInstructions);
		Assert.Contains("list_commands", client.ServerInstructions);
		Assert.Contains("Coordinates are in sectors.", client.ServerInstructions);
		Assert.AreEqual(host.Name, client.ServerInfo?.Name);
	}

	[TestMethod]
	public async Task ListCommands_ShowsIdKindTitleCategoryAndDescriptionOfEachQueryAndAction()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("list_commands");

		Assert.AreNotEqual(true, result.IsError);
		string[] lines = result.Text().Split('\n');
		Assert.AreEqual("Showing 1-10 of 10 commands.", lines[0]);

		Assert.Contains("rooms.rotate | action | Rotate rooms | Rooms | Turns rooms by quarter turns. Prefer it to editing the sectors.", lines);
		Assert.Contains("rooms.list | query | List rooms | Rooms | -", lines);
		Assert.Contains("view.capture | query | - | - | -", lines);
	}

	[TestMethod]
	public async Task ListCommands_HidesInteractiveCommandsAndPresets()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		string text = (await client.CallAsync("list_commands")).Text();

		Assert.DoesNotContain("window.settings", text);
		Assert.DoesNotContain("rooms.rotateClockwise", text);
		Assert.DoesNotContain("interactive", text);
	}

	[TestMethod]
	public async Task ListCommands_Filter_KeepsTheCommandsWhoseTextHoldsEveryWordInAnyCase()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		string queries = (await client.CallAsync("list_commands", """{"filter":"QUERY"}""")).Text();
		string rooms = (await client.CallAsync("list_commands", """{"filter":"query  rooms"}""")).Text();
		string titled = (await client.CallAsync("list_commands", """{"filter":"rotate"}""")).Text();

		Assert.StartsWith("Showing 1-3 of 3 commands.", queries);
		Assert.DoesNotContain("rooms.rotate ", queries);
		Assert.StartsWith("Showing 1-1 of 1 commands.", rooms);
		Assert.Contains("rooms.list", rooms);
		Assert.StartsWith("Showing 1-1 of 1 commands.", titled, "The preset that also matches is hidden.");
	}

	[TestMethod]
	public async Task ListCommands_AFilterThatMatchesNothing_SaysSo()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("list_commands", """{"filter":"zzz"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("No command matches the filter 'zzz'.", result.Text());
	}

	[TestMethod]
	public async Task ListCommands_ACatalogOfHundredsOfCommands_ComesInPagesOfOneHundred()
	{
		CommandDescriptor[] commands =
		[
			.. Enumerable
				.Range(0, 250)
				.Select(index => CommandDescriptor.Create<int>($"c.{index:000}", CommandKind.Query, (_, _) => Task.FromResult(index))),
		];

		await using var host = McpTestHost.Start(commands);
		McpClient client = await host.ConnectAsync();

		string first = (await client.CallAsync("list_commands")).Text();
		string second = (await client.CallAsync("list_commands", """{"offset":100}""")).Text();
		string third = (await client.CallAsync("list_commands", """{"offset":200}""")).Text();

		CallToolResult past = await client.CallAsync("list_commands", """{"offset":500}""");

		string[] firstLines = first.Split('\n');

		Assert.AreEqual("Showing 1-100 of 250 commands.", firstLines[0]);
		Assert.AreEqual("c.000 | query | - | - | -", firstLines[1]);
		Assert.AreEqual("Pass offset 100 to read the next page, or filter to narrow the list.", firstLines[^1]);
		Assert.AreEqual(102, firstLines.Length);

		Assert.StartsWith("Showing 101-200 of 250 commands.", second);
		Assert.Contains("c.100 | query", second);
		Assert.Contains("Pass offset 200", second);

		Assert.StartsWith("Showing 201-250 of 250 commands.", third);
		Assert.DoesNotContain("Pass offset", third);
		Assert.AreEqual("The offset 500 is past the end: 250 commands match.", past.Text());
	}

	[TestMethod]
	[DataRow("""{"filter":3}""", "'filter' must be a string.")]
	[DataRow("""{"offset":-1}""", "'offset' must be a whole number from 0.")]
	[DataRow("""{"offset":"1"}""", "'offset' must be a whole number from 0.")]
	[DataRow("""{"offset":1.5}""", "'offset' must be a whole number from 0.")]
	public async Task ListCommands_InvalidArguments_AreAnErrorThatNamesTheArgument(string arguments, string expected)
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("list_commands", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual($"InvalidArguments: {expected}", result.Text());
	}

	[TestMethod]
	public async Task DescribeCommand_ReturnsKindTitleCategoryAndTheSchemaOfTheArguments()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("describe_command", """{"id":"rooms.rotate"}""");

		Assert.AreNotEqual(true, result.IsError);
		using var description = JsonDocument.Parse(result.Text());

		JsonElement root = description.RootElement;

		Assert.AreEqual("rooms.rotate", root.GetProperty("id").GetString());
		Assert.AreEqual("action", root.GetProperty("kind").GetString());
		Assert.AreEqual("Rotate rooms", root.GetProperty("title").GetString());
		Assert.AreEqual("Rooms", root.GetProperty("category").GetString());

		Assert.AreEqual(
			"integer",
			root.GetProperty("arguments").GetProperty("properties").GetProperty("quarterTurns").GetProperty("type").GetString()
		);

		Assert.AreEqual("quarterTurns", root.GetProperty("arguments").GetProperty("required")[0].GetString());
	}

	[TestMethod]
	public async Task DescribeCommand_OfACommandWithoutTitleOrCategory_LeavesThemOut()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		using var description = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"view.capture"}""")).Text());

		Assert.IsFalse(description.RootElement.TryGetProperty("title", out _));
		Assert.IsFalse(description.RootElement.TryGetProperty("category", out _));
		Assert.AreEqual(JsonValueKind.Object, description.RootElement.GetProperty("arguments").ValueKind);
	}

	[TestMethod]
	public async Task DescribeCommand_OfAnInteractiveCommandOrAPreset_IsRefusedWithTheReason()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult interactive = await client.CallAsync("describe_command", """{"id":"window.settings"}""");
		CallToolResult preset = await client.CallAsync("describe_command", """{"id":"rooms.rotateClockwise"}""");

		Assert.AreEqual(true, interactive.IsError);
		Assert.StartsWith("Refused: The command 'window.settings' is interactive, which means it needs a person", interactive.Text());
		Assert.AreEqual(true, preset.IsError);
		Assert.StartsWith("Refused: The command 'rooms.rotateClockwise' is a preset", preset.Text());
	}

	[TestMethod]
	[DataRow("""{"filtr":"rooms"}""", "InvalidArguments: The tool 'list_commands' has no argument 'filtr'. It takes: filter, offset.")]
	[DataRow(
		"""{"Filter":"rooms","skip":1}""",
		"InvalidArguments: The tool 'list_commands' has no arguments 'Filter', 'skip'. It takes: filter, offset."
	)]
	[DataRow(
		"""{"a":1,"b":2,"c":3,"d":4,"e":5,"f":6,"g":7}""",
		"InvalidArguments: The tool 'list_commands' has no arguments 'a', 'b', 'c', 'd', 'e' and 2 more. It takes: filter, offset."
	)]
	public async Task ListCommands_AKeyOutsideTheSchema_IsAnInvalidArgumentsErrorThatNamesTheAllowedKeys(string arguments, string expected)
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("list_commands", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual(expected, result.Text());
	}

	[TestMethod]
	public async Task DescribeCommand_AKeyOutsideTheSchema_IsAnInvalidArgumentsErrorThatNamesTheAllowedKeys()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("describe_command", """{"id":"rooms.list","name":"x"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual("InvalidArguments: The tool 'describe_command' has no argument 'name'. It takes: id, ids.", result.Text());
	}

	[TestMethod]
	public async Task DescribeCommand_AnIdLongerThanTheLimit_IsAnInvalidArgumentsErrorAndTheLimitItselfIsFine()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult tooLong = await client.CallAsync("describe_command", $$"""{"id":"{{new string('a', 257)}}"}""");
		CallToolResult atLimit = await client.CallAsync("describe_command", $$"""{"id":"{{new string('a', 256)}}"}""");

		Assert.AreEqual(true, tooLong.IsError);

		Assert.AreEqual("InvalidArguments: 'id' is longer than 256 characters, the longest a command id can be.", tooLong.Text());

		Assert.StartsWith("NotFound: ", atLimit.Text());
	}

	[TestMethod]
	[DataRow("""{"id":"rooms.spin"}""", "NotFound: No command has the id 'rooms.spin'. Use list_commands to find an id.")]
	[DataRow(
		"""{"id":"rooms spin"}""",
		"InvalidArguments: 'id' holds whitespace or a control character, which no command id does. Use list_commands to find an id."
	)]
	[DataRow("""{}""", "InvalidArguments: 'id' is required. Use list_commands to find an id.")]
	[DataRow("""{"id":""}""", "InvalidArguments: 'id' is required. Use list_commands to find an id.")]
	[DataRow("""{"id":7}""", "InvalidArguments: 'id' must be a string.")]
	public async Task DescribeCommand_AMissingOrBadId_IsAnErrorAnAgentCanActOn(string arguments, string expected)
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("describe_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual(expected, result.Text());
	}

	[TestMethod]
	public async Task CallTool_AnUnknownTool_IsAProtocolError()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		McpProtocolException exception = await Assert.ThrowsExactlyAsync<McpProtocolException>(() => client.CallAsync("delete_everything"));

		Assert.AreEqual(McpErrorCode.InvalidParams, exception.ErrorCode);
	}

	[TestMethod]
	public async Task ListCommands_ReflectsACatalogThatChangesWhileTheServerRuns()
	{
		var catalog = new FakeGrowingCatalog(CommandDescriptor.Create<int>("first.query", CommandKind.Query, (_, _) => Task.FromResult(0)));

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), catalog: catalog);
		McpClient client = await host.ConnectAsync();

		Assert.StartsWith("Showing 1-1 of 1 commands.", (await client.CallAsync("list_commands")).Text());

		catalog.Add(CommandDescriptor.Create<int>("late.query", CommandKind.Query, (_, _) => Task.FromResult(1)));

		string text = (await client.CallAsync("list_commands")).Text();

		Assert.StartsWith("Showing 1-2 of 2 commands.", text);
		Assert.Contains("late.query", text);
	}
}
