using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpServerAttachmentTests
{
	private const int Mebibyte = 1024 * 1024;

	// The smallest per-image limit of a model service, in base64 characters.
	private const int SmallestServiceLimit = 5_000_000;

	private sealed record Shot(int Width);

	private static CommandDescriptor Attaching(string id, params int[] sizes) =>
		CommandDescriptor.Create<Shot>(
			id,
			CommandKind.Query,
			(context, _) =>
			{
				for (int index = 0; index < sizes.Length; index++)
					context.Attach($"shot{index}.png", "image/png", new byte[sizes[index]]);

				return Task.FromResult(new Shot(1));
			}
		);

	[TestMethod]
	public void AttachmentBytesMaximum_DefaultsToThreeMebibytes_AndAcceptsNullForNoBound()
	{
		Assert.AreEqual(3 * Mebibyte, new CommandMcpServerOptions().AttachmentBytesMaximum);
		Assert.IsNull(new CommandMcpServerOptions { AttachmentBytesMaximum = null }.AttachmentBytesMaximum);
		Assert.AreEqual(1, new CommandMcpServerOptions { AttachmentBytesMaximum = 1 }.AttachmentBytesMaximum);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void AttachmentBytesMaximum_ZeroOrNegative_Throws(int value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new CommandMcpServerOptions { AttachmentBytesMaximum = value });

	[TestMethod]
	public async Task RunCommand_AnAttachmentOfExactlyTheLimit_IsSentAndOneByteMoreIsAToolErrorThatNamesTheLimit()
	{
		await using McpTestHost host = McpTestHost.Start(
			[Attaching("at.limit", 1000), Attaching("over.limit", 1001)],
			serverOptions: new CommandMcpServerOptions { AttachmentBytesMaximum = 1000 }
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult sent = await client.CallAsync("run_command", """{"id":"at.limit"}""");
		CallToolResult refused = await client.CallAsync("run_command", """{"id":"over.limit"}""");

		Assert.AreNotEqual(true, sent.IsError);
		Assert.HasCount(2, sent.Content);
		Assert.AreEqual(1000, ((ImageContentBlock)sent.Content[1]).DecodedData.Length);

		Assert.AreEqual(true, refused.IsError);
		Assert.HasCount(1, refused.Content);
		Assert.StartsWith("TooLarge: ", refused.Text());
		Assert.Contains("'shot0.png' holds 1,001 bytes", refused.Text());
		Assert.Contains("at most 1,000 bytes", refused.Text());
	}

	[TestMethod]
	public async Task RunCommand_ARunWithOneAttachmentOverTheLimit_SendsNoneOfThem()
	{
		await using McpTestHost host = McpTestHost.Start(
			[Attaching("mixed", 10, 2000, 10)],
			serverOptions: new CommandMcpServerOptions { AttachmentBytesMaximum = 1000 }
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"mixed"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.HasCount(1, result.Content);
		Assert.Contains("'shot1.png' holds 2,000 bytes", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_AnAttachmentWhenTheBoundIsNull_IsSentWhateverItsSize()
	{
		await using McpTestHost host = McpTestHost.Start(
			[Attaching("large", (3 * Mebibyte) + 1)],
			serverOptions: new CommandMcpServerOptions { AttachmentBytesMaximum = null }
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"large"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.HasCount(2, result.Content);
	}

	[TestMethod]
	public async Task RunCommand_AnAttachmentOfTheDefaultLimit_ReachesAnAgentBelowTheSmallestLimitOfAModelService()
	{
		await using McpTestHost host = McpTestHost.Start([Attaching("at.default", 3 * Mebibyte), Attaching("over.default", (3 * Mebibyte) + 1)]);
		McpClient client = await host.ConnectAsync();

		CallToolResult sent = await client.CallAsync("run_command", """{"id":"at.default"}""");
		CallToolResult refused = await client.CallAsync("run_command", """{"id":"over.default"}""");

		var image = (ImageContentBlock)sent.Content[1];
		int encodedCharacters = image.Data.Length;
		int wireBytes = JsonSerializer.SerializeToUtf8Bytes(sent, McpJsonUtilities.DefaultOptions).Length;

		Assert.AreEqual(4 * Mebibyte, encodedCharacters, "Base64 holds four characters for every three bytes.");
		Assert.IsLessThan(SmallestServiceLimit, wireBytes, $"The whole result is {wireBytes:N0} bytes on the wire.");

		Assert.AreEqual(true, refused.IsError);
		Assert.StartsWith("TooLarge: ", refused.Text());
		Assert.Contains("at most 3,145,728 bytes", refused.Text());
	}

	[TestMethod]
	public async Task RunCommand_ARunThatAttachesTooMuch_StillRanTheCommand()
	{
		int runs = 0;

		CommandDescriptor action = CommandDescriptor.Create<Shot>(
			"big.action",
			CommandKind.Action,
			(context, _) =>
			{
				Interlocked.Increment(ref runs);
				context.Attach("shot.png", "image/png", new byte[20]);

				return Task.FromResult(new Shot(1));
			}
		);

		await using McpTestHost host = McpTestHost.Start([action], serverOptions: new CommandMcpServerOptions { AttachmentBytesMaximum = 10 });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"big.action"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("TooLarge: The command ran, but", result.Text());
		Assert.AreEqual(1, Volatile.Read(ref runs));
		Assert.HasCount(1, host.Ran);
		Assert.AreEqual(CommandRunOutcome.Completed, host.Ran[0].Result.Outcome);
	}
}
