using System.IO.Pipes;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.Toolkit.UserPipes;
using static Nickelony.Toolkit.Commands.Mcp.Lua.Tests.LuaScriptToolTestHost;

namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>
/// Pins the <c>run_script</c> tool through a real bridge: what a script reaches, what it returns, and how it fails.
/// </summary>
[TestClass]
public sealed class LuaScriptToolTests
{
	public sealed record RoomArguments(int Room, string Label = "none");

	public sealed record RoomAnswer(int Room, string Label, int[] Neighbors);

	private static CommandDescriptor Query(string id, int answer) =>
		CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(answer));

	private static CommandDescriptor Describe()
	{
		return CommandDescriptor.Create<RoomArguments, RoomAnswer>(
			"rooms.describe",
			CommandKind.Query,
			(arguments, _, _) => Task.FromResult(new RoomAnswer(arguments.Room, arguments.Label, [arguments.Room + 1, arguments.Room + 2]))
		);
	}

	[TestMethod]
	public async Task RunScript_TwoCommands_ReturnTheAnswerOfTheSecondAndEachRaisesCommandRunCompleted()
	{
		(CallToolResult result, List<CommandRunCompletedEventArgs> ran) = await RunAsync(
			"""
			local first = commands["a"]()
			local second = commands["b"]()
			return second
			""",

			[Query("a", 1), Query("b", 2)]
		);

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("2", TextOf(result));
		Assert.AreSequenceEqual(["a", "b"], ran.Select(run => run.Request.CommandId));
	}

	[TestMethod]
	public async Task RunScript_ACommandWithArguments_ReceivesThemAndAnswersATable()
	{
		(CallToolResult result, _) = await RunAsync(
			"""
			local answer = commands["rooms.describe"]({ room = 4, label = "gate" })
			return { room = answer.room, label = answer.label, first = answer.neighbors[1], count = #answer.neighbors }
			""",

			[Describe()]
		);

		Assert.AreNotEqual(true, result.IsError);

		using var answer = JsonDocument.Parse(TextOf(result));

		Assert.AreEqual(4, answer.RootElement.GetProperty("room").GetInt32());
		Assert.AreEqual("gate", answer.RootElement.GetProperty("label").GetString());
		Assert.AreEqual(5, answer.RootElement.GetProperty("first").GetInt32());
		Assert.AreEqual(2, answer.RootElement.GetProperty("count").GetInt32());
	}

	[TestMethod]
	public async Task RunScript_AnArrayOfValues_ReturnsAJsonArray()
	{
		(CallToolResult result, _) = await RunAsync("local out = {} for i = 1, 3 do out[i] = commands[\"a\"]() + i end return out", [Query("a", 10)]);
		Assert.AreEqual("[11,12,13]", TextOf(result));
	}

	[TestMethod]
	public async Task RunScript_NoValue_Completes()
	{
		(CallToolResult result, _) = await RunAsync("local x = 1", [Query("a", 1)]);

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("Completed.", TextOf(result));
	}

	[TestMethod]
	public async Task RunScript_AFailingCommand_RaisesALuaErrorThatPcallCatches()
	{
		(CallToolResult caught, _) = await RunAsync(
			"""
			local ok, message = pcall(commands["rooms.describe"], { room = "x" })
			return { ok = ok, message = message }
			""",

			[Describe()]
		);

		using var answer = JsonDocument.Parse(TextOf(caught));

		Assert.IsFalse(answer.RootElement.GetProperty("ok").GetBoolean());
		Assert.Contains("InvalidArguments", answer.RootElement.GetProperty("message").GetString()!);

		(CallToolResult uncaught, _) = await RunAsync("""return commands["rooms.describe"]({ room = "x" })""", [Describe()]);

		Assert.AreEqual(true, uncaught.IsError);
		Assert.StartsWith("ScriptError:", TextOf(uncaught));
		Assert.Contains("InvalidArguments", TextOf(uncaught));
	}

	[TestMethod]
	public async Task RunScript_ACommandTheRuleHidesOrAnInteractiveOne_HasNoBinding()
	{
		var pick = CommandDescriptor.Create<int>("pick", CommandKind.Interactive, (_, _) => Task.FromResult(3));

		(CallToolResult result, List<CommandRunCompletedEventArgs> ran) = await RunAsync(
			"""return { shown = type(commands["shown"]), hidden = type(commands["hidden"]), pick = type(commands["pick"]) }""",
			[Query("shown", 1), Query("hidden", 2), pick],
			isExposed: command => command.Id != "hidden"
		);

		Assert.AreEqual("""{"shown":"function","hidden":"nil","pick":"nil"}""", TextOf(result));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public async Task RunScript_TheInterpreter_OffersNoFileProcessOrPrint()
	{
		(CallToolResult result, _) = await RunAsync(
			"""return { type(print), type(dofile), type(loadfile), type(require), type(collectgarbage), type(io), type(os), type(debug), type(string.rep), type(math.floor), type(table.insert) }""",
			[Query("a", 1)]
		);

		Assert.AreEqual("""["nil","nil","nil","nil","nil","nil","nil","nil","function","function","function"]""", TextOf(result));
	}

	[TestMethod]
	public async Task RunScript_ASyntaxError_AnswersScriptError()
	{
		(CallToolResult result, _) = await RunAsync("return (", [Query("a", 1)]);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("ScriptError:", TextOf(result));
	}

	[TestMethod]
	public async Task RunScript_MoreCommandsThanTheBound_RaisesAnError()
	{
		(CallToolResult result, List<CommandRunCompletedEventArgs> ran) = await RunAsync(
			"for i = 1, 10 do commands[\"a\"]() end",
			[Query("a", 1)],
			new LuaScriptToolOptions { MaxCommands = 3 }
		);

		Assert.AreEqual(true, result.IsError);
		Assert.Contains("at most 3 commands", TextOf(result));
		Assert.HasCount(3, ran);
	}

	[TestMethod]
	public async Task RunScript_ACommandThatOutlastsTheTimeout_EndsTheScript()
	{
		var slow = CommandDescriptor.Create<int>(
			"slow",
			CommandKind.Query,

			async (_, cancellationToken) =>
			{
				await Task.Delay(TimeSpan.FromSeconds(30.0), cancellationToken);
				return 1;
			}
		);

		(CallToolResult result, _) = await RunAsync(
			"""return commands["slow"]()""",
			[slow],
			new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(300.0) }
		);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Failed:", TextOf(result));
		Assert.Contains("longer than", TextOf(result));
	}

	[TestMethod]
	public void Descriptor_DoesNotPromiseAnApprovalThatABridgeWithoutOneNeverAsks()
	{
		CommandMcpToolDescriptor tool = LuaScriptToolFactory.Create();

		Assert.DoesNotContain("Every command still needs the approval", tool.Description);
		Assert.Contains("so the user may be asked to approve it", tool.Description);
		Assert.Contains("a limit on the memory", tool.Description);
	}

	[TestMethod]
	public async Task RunScript_AMemberTheSchemaDoesNotDeclare_IsInvalidAndRunsNothing()
	{
		(CallToolResult result, List<CommandRunCompletedEventArgs> ran) = await RunAsync(
			"return commands['a']()",
			[Query("a", 1)],
			extraArguments: new Dictionary<string, object?> { ["timeout"] = 5 }
		);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments:", TextOf(result));
		Assert.Contains("'timeout'", TextOf(result));
		Assert.Contains("It takes: script.", TextOf(result));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public async Task RunScript_AMissingScript_IsInvalid()
	{
		string name = $"t{Guid.NewGuid():N}"[..20];
		var runner = new CommandRunner(new CommandCatalog([Query("a", 1)]));

		await using var server = CommandMcpServer.Start(
			name,
			runner,
			isExposed: _ => true,
			options: new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create()], ApproveEveryRun = true }
		);

		NamedPipeClientStream pipe = UserPipeOperations.CreateClient(UserPipeOperations.PipeName("nmcp", name));

		await using (pipe)
		{
			await pipe.ConnectAsync(5000);

			await using McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

			IList<McpClientTool> tools = await client.ListToolsAsync();
			CallToolResult result = await client.CallToolAsync(LuaScriptToolFactory.ToolName, new Dictionary<string, object?>());

			Assert.AreEqual(LuaScriptToolFactory.ToolName, tools[^1].Name);
			Assert.AreEqual(true, result.IsError);
			Assert.StartsWith("InvalidArguments:", TextOf(result));
		}
	}

	[TestMethod]
	public void Options_ZeroOrNegative_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LuaScriptToolOptions { Timeout = TimeSpan.Zero });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LuaScriptToolOptions { MaxCommands = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LuaScriptToolOptions { MaxMemoryBytes = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LuaScriptToolOptions { MaxJsonBytes = -1 });
		Assert.AreEqual(30.0, LuaScriptToolOptions.Default.Timeout.TotalSeconds);
		Assert.AreEqual(1000, LuaScriptToolOptions.Default.MaxCommands);
		Assert.AreEqual(256L * 1024 * 1024, LuaScriptToolOptions.Default.MaxMemoryBytes);
		Assert.AreEqual(1024 * 1024, LuaScriptToolOptions.Default.MaxJsonBytes);
	}

	[TestMethod]
	public void Json_Conversions_RoundTripTheShapesOfAnAnswer()
	{
		Assert.AreEqual("""{"a":[1,2.5,"x",true]}""", LuaJson.ToText(LuaJson.FromText("""{"a":[1,2.5,"x",true]}"""), 1024, CancellationToken.None));
		Assert.AreEqual(global::Lua.LuaValueType.Nil, LuaJson.FromText("Completed.").Type);
	}
}
