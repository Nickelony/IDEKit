using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpRelayTests
{
	private const string InitializeRequest =
		"""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"relay-test","version":"1"}}}""";

	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

	[TestMethod]
	public async Task AStockClientThatStartsTheRelayAsAProcess_ListsTheToolsAndRunsACommand()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		List<string> relayErrors = [];

		await using McpClient client = await McpClient.CreateAsync(
			new StdioClientTransport(
				new StdioClientTransportOptions
				{
					Command = DotnetHost(),
					Arguments = [Assembly(), "--mcp-relay", host.Name],
					Name = "relay",
					StandardErrorLines = relayErrors.Add,
				}
			)
		);

		ListToolsResult tools = await client.ListToolsAsync(new ListToolsRequestParams());
		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1,"rooms":[3]}}""");

		Assert.AreEqual(host.Name, client.ServerInfo?.Name);

		Assert.AreSequenceEqual(
			["list_commands", "describe_command", "run_command", "query_command"],
			[.. tools.Tools.Select(tool => tool.Name)],
			SequenceOrder.InAnyOrder
		);

		Assert.AreEqual("""{"rooms":[3]}""", result.Text());
		Assert.IsEmpty(relayErrors, "A relay that works writes nothing to standard error.");
		Assert.HasCount(1, host.Ran);
	}

	[TestMethod]
	public async Task AStockClientThroughTheRelay_IsRefusedAnInteractiveCommand()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());

		await using McpClient client = await McpClient.CreateAsync(
			new StdioClientTransport(
				new StdioClientTransportOptions
				{
					Command = DotnetHost(),
					Arguments = [Assembly(), "--mcp-relay", host.Name],
					Name = "relay",
				}
			)
		);

		CallToolResult result = await client.CallAsync("run_command", """{"id":"window.settings"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused: ", result.Text());
		Assert.AreEqual(0, commands.InteractiveRuns);
	}

	[TestMethod]
	public async Task TheApplicationIsNotRunning_TheRelayExitsWithOneAndNamesTheBridge()
	{
		string name = McpTestHost.UniqueName();

		using Process relay = StartRelay("--mcp-relay-wait", name, "300");

		Task<string> error = relay.StandardError.ReadToEndAsync();
		Task<string> output = relay.StandardOutput.ReadToEndAsync();

		await relay.WaitForExitAsync().WaitAsync(s_timeout);

		Assert.AreEqual(1, relay.ExitCode);
		Assert.Contains($"Cannot reach the agent bridge '{name}'.", await error);
		Assert.Contains("The application is not running", await error);
		Assert.AreEqual(string.Empty, await output, "Standard output carries protocol and nothing else.");
	}

	[TestMethod]
	public async Task TheApplicationIsNotRunning_AStockClientSeesTheMessageOfTheRelay()
	{
		string name = McpTestHost.UniqueName();
		List<string> relayErrors = [];

		Exception exception = await Assert.ThrowsAsync<Exception>(() =>
			McpClient.CreateAsync(
				new StdioClientTransport(
					new StdioClientTransportOptions
					{
						Command = DotnetHost(),
						Arguments = [Assembly(), "--mcp-relay-wait", name, "300"],
						Name = "relay",
						StandardErrorLines = relayErrors.Add,
					}
				)
			)
		);

		Assert.Contains("exited", exception.Message);

		await TestPolling.UntilAsync(
			() => relayErrors.Any(line => line.Contains("Cannot reach the agent bridge", StringComparison.Ordinal)),
			s_timeout
		);
	}

	[TestMethod]
	public async Task TheAgentClosingItsInput_EndsTheRelayWithZeroAndNotTheServer()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		using Process relay = StartRelay("--mcp-relay", host.Name);

		await relay.StandardInput.WriteLineAsync(InitializeRequest);
		await relay.StandardInput.FlushAsync();

		string answer = (await relay.StandardOutput.ReadLineAsync().WaitAsync(s_timeout))!;

		Assert.Contains("\"serverInfo\"", answer);

		relay.StandardInput.Close();
		await relay.WaitForExitAsync().WaitAsync(s_timeout);

		Assert.AreEqual(0, relay.ExitCode);
		McpClient next = await host.ConnectAsync();
		Assert.AreNotEqual(true, (await next.CallAsync("list_commands")).IsError, "The server outlives the relay that ended.");
	}

	[TestMethod]
	public async Task TheApplicationStoppingItsBridge_EndsTheRelayWithOneAndSaysSo()
	{
		var host = McpTestHost.Start(new RecordingMcpCommands().All());

		using Process relay = StartRelay("--mcp-relay", host.Name);
		Task<string> error = relay.StandardError.ReadToEndAsync();

		await relay.StandardInput.WriteLineAsync(InitializeRequest);
		await relay.StandardInput.FlushAsync();
		await relay.StandardOutput.ReadLineAsync().WaitAsync(s_timeout);

		await host.DisposeAsync();
		await relay.WaitForExitAsync().WaitAsync(s_timeout);

		Assert.AreEqual(1, relay.ExitCode);
		Assert.Contains($"The application closed the agent bridge '{host.Name}'.", await error);
	}

	[TestMethod]
	public async Task ACanceledRelay_EndsWithZeroAndWritesNothingToStandardError()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		using var input = new AnonymousPipeServerStream(PipeDirection.In);
		using var output = new MemoryStream();
		using var error = new StringWriter();
		using var cancellation = new CancellationTokenSource();

		Task<int> relay = CommandMcpRelay.RunAsync(
			name: host.Name,
			input,
			output,
			error,
			connectTimeout: TimeSpan.FromSeconds(5),
			cancellationToken: cancellation.Token
		);

		await Task.Delay(300);
		await cancellation.CancelAsync();

		Assert.AreEqual(0, await relay.WaitAsync(s_timeout));
		Assert.AreEqual(string.Empty, error.ToString());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task ASquatterOfLowIntegrityOnThePipeName_IsRefusedAndNeverSeesTheAgent()
	{
		string name = McpTestHost.UniqueName();

		// The bridge is off, and a process of low integrity of the same user serves the name, so the owner check of the client passes.
		await using NamedPipeServerStream squatter = FakeLowIntegrityServer.Serve(CommandMcpPipe.PipeName(name));

		using var input = new MemoryStream(Encoding.UTF8.GetBytes(InitializeRequest + Environment.NewLine));
		using var output = new MemoryStream();
		using var error = new StringWriter();

		int exitCode = await CommandMcpRelay.RunAsync(name, input, output, error, connectTimeout: TimeSpan.FromSeconds(5), CancellationToken.None)
			.WaitAsync(s_timeout);

		Assert.AreEqual(1, exitCode);
		Assert.Contains("lower integrity", error.ToString());
		Assert.AreEqual(0, output.Length, "Nothing of the squatter reaches the agent.");

		// The squatter read nothing from the agent: the relay hung up before it wrote.
		Assert.IsFalse(squatter.IsConnected && squatter.CanRead && await ReadsAnything(squatter));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task AServerThatHangsUpAfterTheConnect_EndsTheRelayWithOneAndTheHangUpSentence()
	{
		// The server hangs the pipe up after the client connected and before the label is read, so the read fails for certain.
		string name = McpTestHost.UniqueName();

		await using NamedPipeServerStream server = UserPipeOperations.CreateServer(CommandMcpPipe.PipeName(name), isFirstInstance: true);

		using var input = new AnonymousPipeServerStream(PipeDirection.In);
		using var output = new MemoryStream();
		using var error = new StringWriter();

		int exitCode = await CommandMcpRelay
			.RunAsync(
				name,
				input,
				output,
				error,
				connectTimeout: TimeSpan.FromSeconds(5),
				connectAsync: async (pipe, timeout, token) =>
				{
					Task accepted = server.WaitForConnectionAsync(token);

					await pipe.ConnectAsync((int)timeout.TotalMilliseconds, token);
					await accepted;

					server.Disconnect();

					UserPipeOperations.VerifyServer(pipe);
				},
				CancellationToken.None
			)
			.WaitAsync(s_timeout);

		Assert.AreEqual(1, exitCode);
		Assert.Contains("closed the connection at once", error.ToString());
		Assert.DoesNotContain("lower integrity", error.ToString());
		Assert.AreEqual(0, output.Length);
	}

	[TestMethod]
	public async Task AConnectThatTheRuntimeEndsAsDisconnected_EndsTheRelayWithOneAndTheHangUpSentence()
	{
		// The owner check of the runtime, inside the connect, ends this way when the server hung up first; which of the two ends a real server
		// causes is a matter of timing, so this connect ends as the runtime does.
		using var input = new AnonymousPipeServerStream(PipeDirection.In);
		using var output = new MemoryStream();
		using var error = new StringWriter();

		int exitCode = await CommandMcpRelay
			.RunAsync(
				McpTestHost.UniqueName(),
				input,
				output,
				error,
				connectTimeout: TimeSpan.FromSeconds(5),
				connectAsync: (_, _, _) => throw new InvalidOperationException("The pipe has been disconnected."),
				CancellationToken.None
			)
			.WaitAsync(s_timeout);

		Assert.AreEqual(1, exitCode);
		Assert.Contains("closed the connection at once", error.ToString());
		Assert.AreEqual(0, output.Length);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task AServerThatHangsUpAtOnce_EndsTheRelayWithOneAndASentence_EverySingleTime()
	{
		// A server of another program hangs the pipe up as soon as it accepts, and the relay of a real server ends at the owner check of the
		// runtime, at the label, or after the connect, which is a matter of timing. The two tests above pin the first two ends; this one runs
		// the real thing end to end.
		for (int round = 0; round < 100; round++)
		{
			string name = McpTestHost.UniqueName();

			await using NamedPipeServerStream server = UserPipeOperations.CreateServer(CommandMcpPipe.PipeName(name), isFirstInstance: true);

			Task hangingUp = Task.Run(async () =>
			{
				await server.WaitForConnectionAsync();
				server.Disconnect();
			});

			using var input = new AnonymousPipeServerStream(PipeDirection.In);
			using var output = new MemoryStream();
			using var error = new StringWriter();

			int exitCode = await CommandMcpRelay.RunAsync(name, input, output, error, connectTimeout: TimeSpan.FromSeconds(5), CancellationToken.None)
				.WaitAsync(s_timeout);

			await hangingUp;

			Assert.AreEqual(1, exitCode, $"Round {round}.");
			Assert.AreNotEqual(string.Empty, error.ToString(), $"Round {round}.");
			Assert.AreEqual(0, output.Length, $"Round {round}.");
		}
	}

	private static async Task<bool> ReadsAnything(Stream stream)
	{
		byte[] buffer = new byte[16];

		using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

		try
		{
			return await stream.ReadAsync(buffer, cancellation.Token) > 0;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (IOException)
		{
			return false;
		}
	}

	[TestMethod]
	public async Task RunAsync_AnInvalidName_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => CommandMcpRelay.RunAsync("two words"));

	private static Process StartRelay(params string[] arguments)
	{
		var info = new ProcessStartInfo(DotnetHost())
		{
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardInputEncoding = new UTF8Encoding(false),
		};

		info.ArgumentList.Add(Assembly());

		foreach (string argument in arguments)
			info.ArgumentList.Add(argument);

		return Process.Start(info)!;
	}

	// The test assembly is the host executable of these tests: it runs the relay when it is started with a flag.
	private static string Assembly() => typeof(CommandMcpRelayTests).Assembly.Location;

	private static string DotnetHost()
	{
		string root = Path.GetFullPath(Path.Combine(path1: RuntimeEnvironment.GetRuntimeDirectory(), path2: "..", path3: "..", path4: ".."));
		string host = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");

		return File.Exists(host) ? host : "dotnet";
	}
}
