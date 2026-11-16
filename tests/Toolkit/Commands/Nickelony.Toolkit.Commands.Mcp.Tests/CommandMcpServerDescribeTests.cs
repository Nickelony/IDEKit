using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins what <c>describe_command</c> answers: the schemas of a command, and the descriptions of several commands
/// in one call.
/// </summary>
[TestClass]
public sealed class CommandMcpServerDescribeTests
{
	public sealed record CountArguments(int Rooms = 1);

	public sealed record CountResult(int Total, string Unit);

	private static CommandDescriptor Counting()
	{
		return CommandDescriptor.Create<CountArguments, CountResult>(
			"rooms.count",
			CommandKind.Query,
			(_, _, _) => Task.FromResult(new CountResult(1, "rooms"))
		);
	}

	private static CommandDescriptor Resetting() =>
		CommandDescriptor.CreateWithoutResult("rooms.reset", CommandKind.Action, (_, _) => Task.CompletedTask);

	private static CommandDescriptor Interactive() =>
		CommandDescriptor.Create<int>("rooms.pick", CommandKind.Interactive, (_, _) => Task.FromResult(1));

	[TestMethod]
	public async Task DescribeCommand_ATypedCommand_HasAResultSchemaThatMatchesTheType()
	{
		await using var host = McpTestHost.Start([Counting()]);
		McpClient client = await host.ConnectAsync();

		using var description = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"rooms.count"}""")).Text());

		Assert.AreEqual(
			"""{"type":"object","properties":{"total":{"type":"integer"},"unit":{"type":"string"}},"required":["total","unit"],"additionalProperties":false}""",
			description.RootElement.GetProperty("result").GetRawText()
		);

		Assert.AreEqual(Counting().ResultSchema?.GetRawText(), description.RootElement.GetProperty("result").GetRawText());
		Assert.IsTrue(description.RootElement.TryGetProperty("arguments", out _));
	}

	[TestMethod]
	public async Task DescribeCommand_ACommandWithoutAResult_HasNoResultMember()
	{
		await using var host = McpTestHost.Start([Resetting()]);
		McpClient client = await host.ConnectAsync();

		using var description = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"rooms.reset"}""")).Text());

		Assert.IsFalse(description.RootElement.TryGetProperty("result", out _));
		Assert.AreEqual("rooms.reset", description.RootElement.GetProperty("id").GetString());
	}

	[TestMethod]
	public async Task DescribeCommand_TwoIds_AnswersBothInOrder()
	{
		await using var host = McpTestHost.Start([Counting(), Resetting()]);
		McpClient client = await host.ConnectAsync();

		using var descriptions = JsonDocument.Parse((await client.CallAsync("describe_command", """{"ids":["rooms.reset","rooms.count"]}""")).Text());
		JsonElement[] entries = [.. descriptions.RootElement.EnumerateArray()];

		Assert.HasCount(2, entries);
		Assert.AreEqual("rooms.reset", entries[0].GetProperty("id").GetString());
		Assert.IsFalse(entries[0].TryGetProperty("result", out _));
		Assert.AreEqual("rooms.count", entries[1].GetProperty("id").GetString());
		Assert.IsTrue(entries[1].TryGetProperty("result", out _));
	}

	[TestMethod]
	public async Task DescribeCommand_AnUnknownIdBesideAKnownOne_AnswersNotFoundWithoutHidingTheOther()
	{
		await using var host = McpTestHost.Start([Counting()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("describe_command", """{"ids":["rooms.missing","rooms.count"]}""");

		Assert.AreNotEqual(true, result.IsError);

		using var descriptions = JsonDocument.Parse(result.Text());
		JsonElement[] entries = [.. descriptions.RootElement.EnumerateArray()];

		Assert.AreEqual("rooms.missing", entries[0].GetProperty("id").GetString());
		Assert.AreEqual("NotFound", entries[0].GetProperty("error").GetString());
		Assert.Contains("list_commands", entries[0].GetProperty("message").GetString()!);
		Assert.AreEqual("rooms.count", entries[1].GetProperty("id").GetString());
		Assert.IsFalse(entries[1].TryGetProperty("error", out _));
	}

	[TestMethod]
	public async Task DescribeCommand_AnInteractiveCommandBesideAKnownOne_AnswersRefusedForIt()
	{
		await using var host = McpTestHost.Start([Counting(), Interactive()]);
		McpClient client = await host.ConnectAsync();

		using var descriptions = JsonDocument.Parse((await client.CallAsync("describe_command", """{"ids":["rooms.pick","rooms.count"]}""")).Text());
		JsonElement[] entries = [.. descriptions.RootElement.EnumerateArray()];

		Assert.AreEqual("Refused", entries[0].GetProperty("error").GetString());
		Assert.IsFalse(entries[1].TryGetProperty("error", out _));
	}

	[TestMethod]
	public async Task DescribeCommand_TheSingleIdStaysValid()
	{
		await using var host = McpTestHost.Start([Counting()]);
		McpClient client = await host.ConnectAsync();

		using var description = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"rooms.count"}""")).Text());

		Assert.AreEqual(JsonValueKind.Object, description.RootElement.ValueKind);
		Assert.AreEqual("rooms.count", description.RootElement.GetProperty("id").GetString());
	}

	[TestMethod]
	[DataRow("""{"id":"rooms.count","ids":["rooms.count"]}""")]
	[DataRow("""{"ids":[]}""")]
	[DataRow("""{"ids":"rooms.count"}""")]
	[DataRow("""{"ids":[1]}""")]
	[DataRow("{}")]
	public async Task DescribeCommand_ArgumentsThatGiveNoUsableId_AreInvalid(string arguments)
	{
		await using var host = McpTestHost.Start([Counting()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("describe_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments:", result.Text());
	}

	[TestMethod]
	public async Task DescribeCommand_MoreIdsThanTheBound_AreInvalid()
	{
		await using var host = McpTestHost.Start([Counting()]);
		McpClient client = await host.ConnectAsync();

		string ids = string.Join(",", Enumerable.Repeat("\"rooms.count\"", CommandMcpToolSet.MaxDescribedIds + 1));

		CallToolResult result = await client.CallAsync("describe_command", $$"""{"ids":[{{ids}}]}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments:", result.Text());
	}
}
