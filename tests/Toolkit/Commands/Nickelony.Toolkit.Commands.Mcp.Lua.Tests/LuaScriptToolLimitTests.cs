using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using static Nickelony.Toolkit.Commands.Mcp.Lua.Tests.LuaScriptToolTestHost;

namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>
/// Pins what bounds a script besides the commands it calls: its time, the memory it allocates and the JSON it sends.
/// </summary>
[TestClass]
public sealed class LuaScriptToolLimitTests
{
	private static readonly LuaScriptToolOptions s_small = new() { MaxMemoryBytes = 32L * 1024 * 1024, Timeout = TimeSpan.FromSeconds(20.0) };

	public sealed record EchoArguments(JsonElement Value);

	private static CommandDescriptor Echo() =>
		CommandDescriptor.Create<EchoArguments, int>("echo", CommandKind.Query, (_, _, _) => Task.FromResult(1));

	private static CommandDescriptor Query(string id, int answer) =>
		CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(answer));

	[TestMethod]
	public async Task ReturnTable_ThatHoldsItselfTwiceAtEachLevel_EndsTheScriptBeforeItWritesTheText()
	{
		long before = GC.GetTotalAllocatedBytes(precise: true);
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync("local a = {} for depth = 1, 30 do a = { a, a } end return a", [Query("a", 1)]);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("ScriptError:", TextOf(result));
		Assert.Contains("larger than 1048576 bytes of JSON", TextOf(result));
		Assert.IsLessThan(10_000, watch.ElapsedMilliseconds, "a depth that doubles 30 times must end at the byte bound, not at the end of the walk");
		Assert.IsLessThan(128L * 1024 * 1024, GC.GetTotalAllocatedBytes(precise: true) - before);
	}

	[TestMethod]
	public async Task CommandArguments_ThatAreLargerThanTheBound_RaiseALuaErrorThatPcallCatchesAndRunNothing()
	{
		(CallToolResult result, List<CommandRunCompletedEventArgs> ran) = await RunAsync(
			"""
			local a = {}
			for depth = 1, 30 do a = { a, a } end
			local ok, message = pcall(commands["echo"], { value = a })
			return { ok = ok, message = message }
			""",

			[Echo()]
		);

		Assert.AreNotEqual(true, result.IsError, TextOf(result));

		Assert.Contains("\"ok\":false", TextOf(result));
		Assert.Contains("larger than 1048576 bytes of JSON", TextOf(result));

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public async Task MaxJsonBytes_BoundsTheResultOfTheScript()
	{
		(CallToolResult within, _) = await RunAsync("return string.rep('x', 100)", [Query("a", 1)], new LuaScriptToolOptions { MaxJsonBytes = 200 });
		(CallToolResult beyond, _) = await RunAsync("return string.rep('x', 300)", [Query("a", 1)], new LuaScriptToolOptions { MaxJsonBytes = 200 });

		Assert.AreNotEqual(true, within.IsError);
		Assert.AreEqual(true, beyond.IsError);
		Assert.Contains("larger than 200 bytes of JSON", TextOf(beyond));
	}

	[TestMethod]
	[DataRow("string.rep('x', 400000000)")]
	[DataRow("string.rep('x', '400000000')", DisplayName = "A count written as text is read as the function reads it")]
	[DataRow("string.rep('x', 1e9)")]
	[DataRow("('x'):rep(400000000)")]
	[DataRow("string.rep('ab', 400000, 'cd')")]
	[DataRow("string.rep(string.rep('x', 500000), 500000)")]
	public async Task StringRep_ThatWouldBuildMoreThanTheBound_RaisesALuaErrorThatPcallCatches(string call)
	{
		long before = GC.GetTotalAllocatedBytes(precise: true);

		(CallToolResult result, _) = await RunAsync(
			$"local ok, message = pcall(function() return #{call} end) return {{ ok = ok, message = message }}",
			[Query("a", 1)],
			s_small
		);

		Assert.Contains("\"ok\":false", TextOf(result));
		Assert.Contains("string.rep would build", TextOf(result));

		Assert.IsLessThan(64L * 1024 * 1024, GC.GetTotalAllocatedBytes(precise: true) - before);
	}

	[TestMethod]
	public async Task StringRep_WithinTheBound_BehavesAsTheLibraryFunctionDoes()
	{
		(CallToolResult result, _) = await RunAsync(
			"""return { string.rep('ab', 3), string.rep('ab', 3, '-'), string.rep('x', 0), string.rep('x', -5), string.rep('x', '2'), ('y'):rep(2) }""",
			[Query("a", 1)]
		);

		Assert.AreEqual("""["ababab","ab-ab-ab","","","xx","yy"]""", TextOf(result));
	}

	[TestMethod]
	public async Task TableConcat_ThatWouldBuildMoreThanTheBound_RaisesALuaErrorThatPcallCatches()
	{
		(CallToolResult result, _) = await RunAsync(
			"""
			local piece = string.rep('x', 400000)
			local t = {}
			for i = 1, 200 do t[i] = piece end
			local ok, message = pcall(table.concat, t, ',')
			local ok2, message2 = pcall(table.concat, t, string.rep('s', 300000), 1, 100)
			return { ok, message, ok2, message2 }
			""",

			[Query("a", 1)],
			s_small
		);

		string text = TextOf(result);

		Assert.Contains("table.concat would build", text);
		Assert.IsFalse(text.Contains("true", StringComparison.Ordinal), text);
	}

	[TestMethod]
	public async Task TableConcat_WithinTheBound_BehavesAsTheLibraryFunctionDoes()
	{
		(CallToolResult result, _) = await RunAsync(
			"""return { table.concat({ 1, 2, 'c' }, ','), table.concat({ 'a', 'b', 'c' }, '', 2), table.concat({ 'a', 'b', 'c' }, '-', 1, 2), table.concat({}), table.concat({ 'x' }, ',', '1', '1') }""",
			[Query("a", 1)]
		);

		Assert.AreEqual("""["1,2,c","bc","a-b","","x"]""", TextOf(result));
	}

	[TestMethod]
	public async Task TableConcat_AnItemThatIsNoStringStillRaisesTheLibraryError()
	{
		(CallToolResult result, _) = await RunAsync("return table.concat({ 'a', {}, 'c' }, ',')", [Query("a", 1)]);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("ScriptError:", TextOf(result));
		Assert.Contains("invalid value", TextOf(result));
	}

	[TestMethod]
	public async Task Concatenation_ThatDoublesAString_EndsTheScriptAndNamesTheMemoryBound()
	{
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync("local s = 'x' for i = 1, 60 do s = s .. s end return #s", [Query("a", 1)], s_small);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Failed:", TextOf(result));
		Assert.Contains("grew the memory of the application by more than 32 MiB", TextOf(result));
		Assert.IsLessThan(15_000, watch.ElapsedMilliseconds);
	}

	[TestMethod]
	public async Task Concatenation_ThatTheScriptCatches_CannotKeepTheScriptRunning()
	{
		(CallToolResult result, _) = await RunAsync(
			"local s = 'x' local n = 0 while true do pcall(function() s = s .. s end) n = n + 1 end",
			[Query("a", 1)],
			s_small
		);

		Assert.AreEqual(true, result.IsError);
		Assert.Contains("grew the memory", TextOf(result));
	}

	[TestMethod]
	public async Task AScriptThatGrowsATableForever_EndsAtTheMemoryBoundBeforeTheTimeout()
	{
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync("local t = {} local i = 0 while true do i = i + 1 t[i] = { i } end", [Query("a", 1)], s_small);

		Assert.AreEqual(true, result.IsError);
		Assert.Contains("grew the memory", TextOf(result));
		Assert.IsLessThan(18_000, watch.ElapsedMilliseconds, "the memory bound ends the script long before the timeout of 20 seconds");
	}

	[TestMethod]
	public async Task AScriptThatBuildsALargeTableAndIsWithinTheBound_Completes()
	{
		(CallToolResult result, _) = await RunAsync(
			"local t = {} for i = 1, 3000000 do t[i] = i * 2 end local sum = 0 for i = 1, #t do sum = sum + t[i] end return sum",
			[Query("a", 1)]
		);

		Assert.AreNotEqual(true, result.IsError, TextOf(result));
		Assert.AreEqual("9000003000000", TextOf(result));
	}

	[TestMethod]
	public async Task CollectGarbage_IsNotOffered()
	{
		(CallToolResult result, _) = await RunAsync("return pcall(function() return collectgarbage('collect') end)", [Query("a", 1)]);

		Assert.StartsWith("[false,", TextOf(result));
		Assert.Contains("nil value", TextOf(result));
	}

	[TestMethod]
	[DataRow("string.find(subject, '.-.-.-b')")]
	[DataRow("string.match(subject, '.-.-.-b')")]
	[DataRow("string.gsub(subject, '.-.-.-b', 'x')")]
	[DataRow("string.gmatch(subject, '.-.-.-b')()")]
	[DataRow("subject:find('a*a*a*a*a*b')")]
	[DataRow("subject:gsub('a*a*a*a*a*b', function() return 'x' end)")]
	public async Task PatternFunction_ThatBacktracksForLong_EndsAtTheTimeoutInsteadOfRunningOn(string call)
	{
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync(
			$"local subject = string.rep('a', 3000) return {call}",
			[Query("a", 1)],
			new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(300.0) }
		);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Failed:", TextOf(result));
		Assert.Contains("longer than", TextOf(result));
		Assert.IsLessThan(10_000, watch.ElapsedMilliseconds, "the matcher must check the token while it backtracks");
	}

	[TestMethod]
	[DataRow("string.rep('', 1000000000)")]
	[DataRow("string.rep('', 1000000000, '')")]
	[DataRow("(''):rep(1000000000)")]
	[DataRow("string.rep('', 1e15, '')")]
	public async Task StringRep_OfNothing_AnswersAtOnceWhateverTheCount(string call)
	{
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync(
			$"return #{call}",
			[Query("a", 1)],
			new LuaScriptToolOptions { Timeout = TimeSpan.FromSeconds(20.0) }
		);

		Assert.AreNotEqual(true, result.IsError, TextOf(result));
		Assert.IsLessThan(5_000, watch.ElapsedMilliseconds, "a count of a billion over an empty string must not loop a billion times");
	}

	[TestMethod]
	public async Task GSub_WhoseReplacementRepeatsPastTheBound_RaisesALuaErrorThatPcallCatches()
	{
		(CallToolResult result, _) = await RunAsync(
			"""
			local subject = string.rep('x', 10000)
			local ok, message = pcall(string.gsub, subject, '.', string.rep('y', 10000))
			local ok2, message2 = pcall(string.gsub, subject, '.', function() return string.rep('z', 1000) end)
			return { ok, message, ok2, message2 }
			""",

			[Query("a", 1)],
			s_small
		);

		string text = TextOf(result);

		Assert.Contains("string.gsub would build", text);
		Assert.IsFalse(text.Contains("true", StringComparison.Ordinal), text);
	}

	[TestMethod]
	public async Task Timeout_EndsAScriptThatCatchesEveryError()
	{
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync(
			"local n = 0 while true do pcall(function() while true do n = n + 1 end end) end",
			[Query("a", 1)],
			new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(300.0) }
		);

		Assert.AreEqual(true, result.IsError);
		Assert.Contains("longer than", TextOf(result));
		Assert.IsLessThan(10_000, watch.ElapsedMilliseconds);
	}
}
