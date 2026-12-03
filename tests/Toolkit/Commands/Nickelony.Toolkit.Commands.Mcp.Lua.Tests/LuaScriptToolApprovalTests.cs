using System.Diagnostics;
using ModelContextProtocol.Protocol;
using static Nickelony.Toolkit.Commands.Mcp.Lua.Tests.LuaScriptToolTestHost;

namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>
/// Pins how a script and the approval of the user meet: the wait is not the time of the script, and a refusal
/// is a Lua error.
/// </summary>
[TestClass]
public sealed class LuaScriptToolApprovalTests
{
	private static CommandDescriptor Query(string id, int answer) =>
		CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(answer));

	[TestMethod]
	public async Task Script_ACommandWhoseApprovalOutlastsTheTimeout_IsNotCanceledByTheTimeout()
	{
		bool tokenCanceled = false;

		(CallToolResult result, _) = await RunAsync(
			script: "return commands['a']() + 1",
			commands: [Query("a", 41)],
			options: new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(300.0) },

			approve: async (_, token) =>
			{
				try
				{
					await Task.Delay(TimeSpan.FromMilliseconds(900.0), token);
				}
				catch (OperationCanceledException)
				{
					tokenCanceled = true;
					throw;
				}

				return CommandMcpApprovalDecision.AllowForSession;
			}
		);

		Assert.AreNotEqual(true, result.IsError, TextOf(result));
		Assert.AreEqual("42", TextOf(result));
		Assert.IsFalse(tokenCanceled, "the script timeout must not close the dialog of the user");
	}

	[TestMethod]
	public async Task Script_TheTimeAfterTheApproval_StillCountsAgainstTheTimeout()
	{
		var watch = Stopwatch.StartNew();

		(CallToolResult result, _) = await RunAsync(
			script: "local value = commands['a']() while true do value = value + 1 end",
			commands: [Query("a", 1)],
			options: new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(400.0) },

			approve: async (_, token) =>
			{
				await Task.Delay(TimeSpan.FromMilliseconds(600.0), token);
				return CommandMcpApprovalDecision.AllowForSession;
			}
		);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Failed:", TextOf(result));
		Assert.Contains("longer than", TextOf(result));
		Assert.IsGreaterThanOrEqualTo(900, watch.ElapsedMilliseconds, "the wait of 600 ms and the run of 400 ms are both spent");
		Assert.IsLessThan(10_000, watch.ElapsedMilliseconds);
	}

	[TestMethod]
	public async Task Script_ARefusedCommand_RaisesALuaErrorThatNamesTheRefusalAndPcallCatches()
	{
		(CallToolResult result, List<CommandRunCompletedEventArgs> ran) = await RunAsync(
			"local ok, message = pcall(commands['a']) return { ok = ok, message = message }",
			[Query("a", 1)],
			approve: (_, _) => Task.FromResult(CommandMcpApprovalDecision.Deny)
		);

		Assert.AreNotEqual(true, result.IsError, TextOf(result));

		Assert.Contains("\"ok\":false", TextOf(result));
		Assert.Contains("Refused: ", TextOf(result));

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public async Task Script_ACommandAllowedOnce_IsAskedOncePerCall()
	{
		int asks = 0;

		(CallToolResult result, _) = await RunAsync(
			"return commands['a']() + commands['a']()",
			[Query("a", 2)],

			approve: (_, _) =>
			{
				asks++;
				return Task.FromResult(CommandMcpApprovalDecision.AllowOnce);
			}
		);

		Assert.AreEqual("4", TextOf(result));
		Assert.AreEqual(2, asks, "each call asks once: the question grants the run that follows it");
	}

	[TestMethod]
	public async Task Script_TheWaitOfACommandAllowedOnce_IsNotTheTimeOfTheScript()
	{
		(CallToolResult result, _) = await RunAsync(
			script: "return commands['a']() + 1",
			commands: [Query("a", 41)],
			options: new LuaScriptToolOptions { Timeout = TimeSpan.FromMilliseconds(400.0) },

			approve: async (_, token) =>
			{
				await Task.Delay(TimeSpan.FromMilliseconds(700.0), token);
				return CommandMcpApprovalDecision.AllowOnce;
			}
		);

		Assert.AreNotEqual(true, result.IsError, TextOf(result));
		Assert.AreEqual("42", TextOf(result));
	}

	[TestMethod]
	public async Task Script_ACommandThatIsAlreadyApproved_IsNotAskedAgain()
	{
		int asks = 0;

		(CallToolResult result, _) = await RunAsync(
			"return commands['a']() + commands['a']() + commands['a']()",
			[Query("a", 2)],

			approve: (_, _) =>
			{
				asks++;
				return Task.FromResult(CommandMcpApprovalDecision.AllowForSession);
			}
		);

		Assert.AreEqual("6", TextOf(result));
		Assert.AreEqual(1, asks);
	}
}
