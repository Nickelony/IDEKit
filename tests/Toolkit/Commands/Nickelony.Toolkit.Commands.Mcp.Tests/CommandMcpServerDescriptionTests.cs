using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins what an agent reads about a command before it asks for the schema: the description, and a listing a host
/// cannot break with its own text.
/// </summary>
[TestClass]
public sealed class CommandMcpServerDescriptionTests
{
	private static CommandDescriptor Query(string id, string? title = null, string? category = null, string? description = null)
	{
		var command = CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(1));

		if (title is not null)
			command = command.WithTitle(title);

		if (category is not null)
			command = command.WithCategory(category);

		return description is null ? command : command.WithDescription(description);
	}

	private static string[] Rows(string listing) => [.. listing.Split('\n').Skip(1)];

	[TestMethod]
	public async Task ListCommands_ShowsTheDescriptionAsTheLastCell()
	{
		await using var host = McpTestHost.Start([
			Query(id: "rooms.list", title: "List rooms", category: "Rooms", description: "Lists the room ids. Prefer it to guessing ids."),
		]);

		McpClient client = await host.ConnectAsync();

		string[] rows = Rows((await client.CallAsync("list_commands")).Text());

		Assert.AreSequenceEqual(["rooms.list | query | List rooms | Rooms | Lists the room ids. Prefer it to guessing ids."], rows);
	}

	[TestMethod]
	public async Task ListCommands_ACommandWithoutADescription_ShowsADash()
	{
		await using var host = McpTestHost.Start([Query("rooms.list")]);
		McpClient client = await host.ConnectAsync();

		Assert.AreSequenceEqual(["rooms.list | query | - | - | -"], Rows((await client.CallAsync("list_commands")).Text()));
	}

	[TestMethod]
	public async Task ListCommands_AnyTextOfTheHost_CollapsesToOneLineAndNeverSplitsARow()
	{
		await using var host = McpTestHost.Start([
			Query(
				id: "rooms.list",
				title: "List\r\nrooms",
				category: "Rooms | Sectors",
				description: "Lists\nthe\r\n\r\nroom   ids.\tDo not\u2028guess | ever."
			),

			Query(id: "rooms.count", title: "  Count  ", category: " Sec\n tors ", description: "  padded  "),
		]);

		McpClient client = await host.ConnectAsync();

		string text = (await client.CallAsync("list_commands")).Text();
		string[] rows = Rows(text);

		Assert.HasCount(2, rows, "A line break inside a cell must not start a row.");
		Assert.AreEqual("rooms.list | query | List rooms | Rooms / Sectors | Lists the room ids. Do not guess / ever.", rows[0]);
		Assert.AreEqual("rooms.count | query | Count | Sec tors | padded", rows[1]);
	}

	[TestMethod]
	public async Task ListCommands_ADescriptionPastTwoHundredCharacters_IsCutWithAnEllipsisAndDescribeKeepsItWhole()
	{
		string description = string.Concat(Enumerable.Repeat("0123456789", 30));

		await using var host = McpTestHost.Start([Query("rooms.list", description: description)]);
		McpClient client = await host.ConnectAsync();

		string row = Rows((await client.CallAsync("list_commands")).Text()).Single();
		string cell = row["rooms.list | query | - | - | ".Length..];

		Assert.AreEqual(CommandMcpToolSet.MaxListedDescriptionCharacters + 3, cell.Length);
		Assert.AreEqual(description[..CommandMcpToolSet.MaxListedDescriptionCharacters] + "...", cell);

		using var described = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"rooms.list"}""")).Text());

		Assert.AreEqual(description, described.RootElement.GetProperty("description").GetString());
	}

	[TestMethod]
	public async Task ListCommands_ADescriptionOfExactlyTwoHundredCharacters_IsNotCut()
	{
		string description = new('x', CommandMcpToolSet.MaxListedDescriptionCharacters);

		await using var host = McpTestHost.Start([Query("rooms.list", description: description)]);
		McpClient client = await host.ConnectAsync();

		Assert.EndsWith($"| {description}", Rows((await client.CallAsync("list_commands")).Text()).Single());
	}

	[TestMethod]
	public async Task ListCommands_TheCutNeverSplitsASurrogatePair()
	{
		string description = new string('x', CommandMcpToolSet.MaxListedDescriptionCharacters - 1) + char.ConvertFromUtf32(0x1F600) + "tail";

		await using var host = McpTestHost.Start([Query("rooms.list", description: description)]);
		McpClient client = await host.ConnectAsync();

		string cell = Rows((await client.CallAsync("list_commands")).Text()).Single()["rooms.list | query | - | - | ".Length..];

		Assert.AreEqual(new string('x', CommandMcpToolSet.MaxListedDescriptionCharacters - 1) + "...", cell);
	}

	[TestMethod]
	public async Task ListCommands_TheFilterSearchesTheDescription()
	{
		await using var host = McpTestHost.Start([
			Query("a.first", "First", description: "Replaces text safely. The text must occur once."),
			Query("b.second", "Second", description: "Replaces a range of offsets."),
			Query("c.third", "Third"),
		]);

		McpClient client = await host.ConnectAsync();

		string safely = (await client.CallAsync("list_commands", """{"filter":"SAFELY text"}""")).Text();
		string offsets = (await client.CallAsync("list_commands", """{"filter":"offsets"}""")).Text();
		string both = (await client.CallAsync("list_commands", """{"filter":"replaces"}""")).Text();

		Assert.AreSequenceEqual(["a.first | query | First | - | Replaces text safely. The text must occur once."], Rows(safely));
		Assert.AreEqual(1, Rows(offsets).Length);
		Assert.Contains("b.second", offsets);
		Assert.AreEqual(2, Rows(both).Length);
	}

	[TestMethod]
	public async Task ListCommands_TheFilterSearchesTheWholeDescriptionAndNotOnlyTheCutPart()
	{
		string description = new string('x', CommandMcpToolSet.MaxListedDescriptionCharacters + 50) + " beyondthecut";

		await using var host = McpTestHost.Start([Query("rooms.list", description: description)]);
		McpClient client = await host.ConnectAsync();

		Assert.StartsWith("Showing 1-1 of 1 commands.", (await client.CallAsync("list_commands", """{"filter":"beyondthecut"}""")).Text());
	}

	[TestMethod]
	public async Task DescribeCommand_ReturnsTheWholeDescriptionWithItsLineBreaks()
	{
		await using var host = McpTestHost.Start([
			Query(id: "rooms.list", title: "List rooms", category: "Rooms", description: "Lists the room ids.\nPrefer it to guessing ids."),
		]);

		McpClient client = await host.ConnectAsync();

		using var described = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"rooms.list"}""")).Text());

		Assert.AreEqual("Lists the room ids.\nPrefer it to guessing ids.", described.RootElement.GetProperty("description").GetString());
	}

	[TestMethod]
	public async Task DescribeCommand_ACommandWithoutADescription_LeavesItOut()
	{
		await using var host = McpTestHost.Start([Query("rooms.list", "List rooms")]);
		McpClient client = await host.ConnectAsync();

		using var described = JsonDocument.Parse((await client.CallAsync("describe_command", """{"id":"rooms.list"}""")).Text());

		Assert.IsFalse(described.RootElement.TryGetProperty("description", out _));
	}

	[TestMethod]
	public async Task ListTools_TheDescriptionsNameTheDescriptionCellAndEveryFailureLabel()
	{
		await using var host = McpTestHost.Start([Query("rooms.list")]);
		McpClient client = await host.ConnectAsync();

		ListToolsResult tools = await client.ListToolsAsync(new ListToolsRequestParams());

		string list = tools.Tools.Single(tool => tool.Name == "list_commands").Description!;
		string run = tools.Tools.Single(tool => tool.Name == "run_command").Description!;

		Assert.Contains("id | kind | title | category | description", list);
		Assert.Contains("description", tools.Tools.Single(tool => tool.Name == "describe_command").Description!);

		foreach (string label in new[] { "NotFound", "InvalidArguments", "Unavailable", "Canceled", "Failed", "Refused", "TooLarge" })
			Assert.Contains(label, run);
	}
}
