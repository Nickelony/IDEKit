using System.IO.Pipes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>
/// Starts a bridge with the <c>run_script</c> tool, runs one script through a real client and reads the answer.
/// </summary>
internal static class LuaScriptToolTestHost
{
	/// <summary>
	/// How long a test waits for an answer, so a script that is not bounded fails the test and never hangs it.
	/// </summary>
	internal static TimeSpan AnswerWait { get; } = TimeSpan.FromSeconds(60.0);

	internal static async Task<(CallToolResult Result, List<CommandRunCompletedEventArgs> Ran)> RunAsync(
		string script,
		IReadOnlyList<CommandDescriptor> commands,
		LuaScriptToolOptions? options = null,
		Func<CommandDescriptor, bool>? isExposed = null,
		Func<CommandMcpApprovalRequest, CancellationToken, Task<CommandMcpApprovalDecision>>? approve = null,
		IReadOnlyDictionary<string, object?>? extraArguments = null
	)
	{
		string name = $"t{Guid.NewGuid():N}"[..20];

		var runner = new CommandRunner(new CommandCatalog(commands));
		var ran = new List<CommandRunCompletedEventArgs>();

		runner.CommandRunCompleted += (_, e) =>
		{
			lock (ran)
				ran.Add(e);
		};

		await using var server = CommandMcpServer.Start(
			name,
			runner,
			isExposed: isExposed ?? (_ => true),
			options: new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create(options)], ApproveAsync = approve, ApproveEveryRun = approve is null }
		);

		NamedPipeClientStream pipe = UserPipeOperations.CreateClient(UserPipeOperations.PipeName("nmcp", name));

		await using (pipe)
		{
			await pipe.ConnectAsync(5000);

			await using McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

			var arguments = new Dictionary<string, object?> { ["script"] = script };

			foreach ((string key, object? value) in extraArguments ?? new Dictionary<string, object?>())
				arguments[key] = value;

			CallToolResult result = await client.CallToolAsync(LuaScriptToolFactory.ToolName, arguments).AsTask().WaitAsync(AnswerWait);

			lock (ran)
				return (result, [.. ran]);
		}
	}

	internal static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
