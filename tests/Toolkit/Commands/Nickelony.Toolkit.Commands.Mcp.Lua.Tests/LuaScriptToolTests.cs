using System.IO.Pipes;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>Pins the <c>run_script</c> tool through a real bridge: what a script reaches, what it returns, and how it fails.</summary>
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

	private static async Task<(CallToolResult Result, List<RanEventArgs> Ran)> RunAsync(
		string script,
		IReadOnlyList<CommandDescriptor> commands,
		LuaScriptToolOptions? options = null,
		Func<CommandDescriptor, bool>? isExposed = null
	)
	{
		string name = $"t{Guid.NewGuid():N}"[..20];

		var runner = new CommandRunner(new CommandCatalog(commands));
		var ran = new List<RanEventArgs>();

		runner.Ran += (_, e) =>
		{
			lock (ran)
				ran.Add(e);
		};

		await using CommandMcpServer server = CommandMcpServer.Start(
			name,
			runner,
			isExposed: isExposed ?? (_ => true),
			options: new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create(options)] }
		);

		NamedPipeClientStream pipe = UserPipe.CreateClient(UserPipe.PipeName("nmcp", name));

		await using (pipe)
		{
			await pipe.ConnectAsync(5000);

			await using McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

			CallToolResult result = await client.CallToolAsync(
				LuaScriptToolFactory.ToolName,
				new Dictionary<string, object?> { ["script"] = script }
			);

			lock (ran)
				return (result, [.. ran]);
		}
	}

	private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

	[TestMethod]
	public async Task RunScript_TwoCommands_ReturnTheAnswerOfTheSecondAndEachRaisesRan()
	{
		(CallToolResult result, List<RanEventArgs> ran) = await RunAsync(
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

		using JsonDocument answer = JsonDocument.Parse(TextOf(result));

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

		using JsonDocument answer = JsonDocument.Parse(TextOf(caught));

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

		(CallToolResult result, List<RanEventArgs> ran) = await RunAsync(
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
			"""return { type(print), type(dofile), type(loadfile), type(require), type(io), type(os), type(debug), type(string.rep), type(math.floor), type(table.insert) }""",
			[Query("a", 1)]
		);

		Assert.AreEqual("""["nil","nil","nil","nil","nil","nil","nil","function","function","function"]""", TextOf(result));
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
		(CallToolResult result, List<RanEventArgs> ran) = await RunAsync(
			"for i = 1, 10 do commands[\"a\"]() end",
			[Query("a", 1)],
			new LuaScriptToolOptions { MaxCommandCount = 3 }
		);

		Assert.AreEqual(true, result.IsError);
		Assert.Contains("at most 3 commands", TextOf(result));
		Assert.HasCount(3, ran);
	}

	[TestMethod]
	public async Task RunScript_ACommandThatOutlastsTheTimeout_EndsTheScript()
	{
		CommandDescriptor slow = CommandDescriptor.Create<int>(
			"slow",
			CommandKind.Query,

			async (_, cancellationToken) =>
			{
				await Task.Delay(TimeSpan.FromSeconds(30.0), cancellationToken);
				return 1;
			}
		);

		(CallToolResult result, _) = await RunAsync("""return commands["slow"]()""", [slow], new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(300.0) });

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Failed:", TextOf(result));
		Assert.Contains("longer than", TextOf(result));
	}

	[TestMethod]
	public async Task RunScript_AMissingScript_IsInvalid()
	{
		string name = $"t{Guid.NewGuid():N}"[..20];
		var runner = new CommandRunner(new CommandCatalog([Query("a", 1)]));

		await using CommandMcpServer server = CommandMcpServer.Start(
			name,
			runner,
			isExposed: _ => true,
			options: new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create()] }
		);

		NamedPipeClientStream pipe = UserPipe.CreateClient(UserPipe.PipeName("nmcp", name));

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
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LuaScriptToolOptions { MaxCommandCount = 0 });
		Assert.AreEqual(30.0, LuaScriptToolOptions.Default.Timeout.TotalSeconds);
		Assert.AreEqual(1000, LuaScriptToolOptions.Default.MaxCommandCount);
	}

	[TestMethod]
	public void Json_Conversions_RoundTripTheShapesOfAnAnswer()
	{
		Assert.AreEqual("""{"a":[1,2.5,"x",true]}""", LuaJson.ToText(LuaJson.FromText("""{"a":[1,2.5,"x",true]}""")));
		Assert.AreEqual(global::Lua.LuaValueType.Nil, LuaJson.FromText("Completed.").Type);
	}
}
