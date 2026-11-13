using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Pins what an agent sees of the former ids and the search aliases of a command.</summary>
[TestClass]
public sealed class CommandMcpServerLookupTests
{
	private static CommandDescriptor Count()
	{
		return CommandDescriptor
			.Create<int>("rooms.count", CommandKind.Query, (_, _) => Task.FromResult(7))
			.WithTitle("Count rooms")
			.WithFormerIds("rooms.total")
			.WithSearchAliases("how many", "tally");
	}

	[TestMethod]
	public async Task ListCommands_ListsTheCurrentIdAndNeverAFormerId()
	{
		await using var host = McpTestHost.Start([Count()]);
		McpClient client = await host.ConnectAsync();

		string text = (await client.CallAsync("list_commands")).Text();

		Assert.Contains("rooms.count | query | Count rooms", text);
		Assert.DoesNotContain("rooms.total", text);
	}

	[TestMethod]
	public async Task ListCommands_Filter_MatchesASearchAlias()
	{
		await using var host = McpTestHost.Start([Count()]);
		McpClient client = await host.ConnectAsync();

		string text = (await client.CallAsync("list_commands", """{"filter":"how many"}""")).Text();

		Assert.StartsWith("Showing 1-1 of 1 commands.", text);
		Assert.Contains("rooms.count", text);
	}

	[TestMethod]
	public async Task QueryCommand_AFormerId_RunsTheCommandUnderItsCurrentId()
	{
		await using var host = McpTestHost.Start([Count()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("query_command", """{"id":"rooms.total"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("7", result.Text());
		Assert.AreEqual("rooms.count", host.Ran.Single().Request.CommandId);
	}

	[TestMethod]
	public async Task RunCommand_AFormerIdOfACommandTheRuleRejects_IsNotFound()
	{
		await using var host = McpTestHost.Start([Count()], isExposed: _ => false);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.total"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual("NotFound: No command has the id 'rooms.total'. Use list_commands to find an id.", result.Text());
		Assert.IsEmpty(host.Ran);
	}
}
