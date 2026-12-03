using System.IO.Pipes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Runs the MCP session of one connected agent over its pipe until the agent disconnects or the server stops.
/// </summary>
/// <remarks>
/// A command that is running when the agent disconnects gets its token canceled, because nobody waits for its answer.
/// The SDK would let it run on, and the session would stay until it ended.
/// </remarks>
internal sealed class CommandMcpSession(
	NamedPipeServerStream pipe,
	string name,
	string instructions,
	CommandMcpToolSet tools,
	CommandMcpServerOptions options,
	ILogger logger
)
{
	/// <summary>
	/// Serves the agent until it disconnects, or until <paramref name="cancellationToken"/> is canceled.
	/// </summary>
	internal async Task RunAsync(CancellationToken cancellationToken)
	{
		using var disconnected = new CancellationTokenSource();

		var transport = new StreamServerTransport(pipe, pipe, name);

		// The channel of incoming messages completes when the agent closes its end of the pipe.
		_ = transport.MessageReader.Completion.ContinueWith(
			continuationAction: _ => CancelQuietly(disconnected),
			cancellationToken: CancellationToken.None,
			continuationOptions: TaskContinuationOptions.ExecuteSynchronously,
			scheduler: TaskScheduler.Default
		);

		var approvals = new CommandMcpApprovalGate(
			options,
			logger,
			turn: tools.ApprovalTurn,
			cancellationToken: disconnected.Token,
			invokeOnHandlerThreadAsync: tools.InvokeOnHandlerThreadAsync,
			refusalHold: tools.RefusalHold
		);

		var server = McpServer.Create(transport, CreateOptions(approvals, disconnected.Token));

		try
		{
			await server.RunAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(false);
			await transport.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static void CancelQuietly(CancellationTokenSource source)
	{
		try
		{
			source.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The session ended first, and nothing is left to cancel.
		}
	}

	private McpServerOptions CreateOptions(CommandMcpApprovalGate approvals, CancellationToken cancellationToken)
	{
		return new()
		{
			ServerInfo = new Implementation { Name = name, Version = typeof(CommandMcpSession).Assembly.GetName().Version?.ToString() ?? "1.0.0" },
			ServerInstructions = instructions,
			Capabilities = new ServerCapabilities { Tools = new ToolsCapability { ListChanged = false } },

			Handlers = new McpServerHandlers
			{
				ListToolsHandler = (_, _) => ValueTask.FromResult(tools.ListTools()),

				CallToolHandler = async (context, requestToken) =>
				{
					using var linked = CancellationTokenSource.CreateLinkedTokenSource(requestToken, cancellationToken);
					string clientName = CommandMcpToolSet.SanitizeClientName(context.Server.ClientInfo?.Name);

					// A client that sent a progress token gets the progress of the call, and the answer follows the last notification.
					CommandMcpProgressSender? progress = context.Params?.ProgressToken is { } token
						? new CommandMcpProgressSender(server: context.Server, token, logger, cancellationToken: linked.Token)
						: null;

					try
					{
						return await tools
							.CallToolAsync(request: context.Params!, approvals, clientName, progress, cancellationToken: linked.Token)
							.ConfigureAwait(false);
					}
					finally
					{
						if (progress is not null)
							await progress.DrainAsync().ConfigureAwait(false);
					}
				},
			},
		};
	}
}
