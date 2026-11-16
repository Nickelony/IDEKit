using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Mcp;

namespace Nickelony.Samples;

/// <summary>
/// Serves the commands of the window that the rule below allows to an agent that connects over a pipe.
/// </summary>
/// <remarks>
/// The keys and the menus reach commands that an agent must not, so <see cref="IsExposedToAgents"/> decides
/// which commands the bridge exposes. The action commands take the document as an optional
/// path and report their result, so an agent can work on a document that is not the active one. The user approves
/// each command the first time an agent runs it in a session, through the question
/// that <see cref="ApproveAsync"/> asks.
/// </remarks>
internal sealed class SampleAgentBridge : IAsyncDisposable
{
	/// <summary>The name of the pipe that the running window and the relay agree on.</summary>
	internal const string PipeName = "nickelony-sample";

	/// <summary>The argument that starts the executable as the relay of an agent instead of as a window.</summary>
	internal const string RelayArgument = "--mcp-relay";

	// The run command starts the program that the settings name, and an agent can edit the settings, so it would run anything through this
	// command. The bridge commands stay with the user who decides whether an agent connects at all.
	private static readonly HashSet<string> s_keptFromAgents =
	[
		SampleCommandIds.Run,
		SampleCommandIds.StartAgentBridge,
		SampleCommandIds.StopAgentBridge,
		SampleCommandIds.ShowAgentSetup,
	];

	// What the tools cannot say about this application: how its text is counted, and which way to edit.
	private const string AgentInstructions =
		"Offsets and lengths count UTF-16 code units from 0, as document.read reports them. Call editor.getContext to see what the person has open and selected, and use editor.goTo, editor.select and editor.revealLine to show them a place, with lines and characters counted from 0. Edit a document with edit.replaceText, which finds the "
		+ "text to replace and needs no offsets, and read the document again with document.read before the next edit. An edit leaves the file unsaved, "
		+ "so call file.save when the changes are final. Use editor.proposeChange instead when the person should accept "
		+ "or reject each change first. After an edit, call editor.getDiagnostics and compare its version with the version of the edit, because "
		+ "the diagnostics of an older version are not yet the answer. Use editor.getDocumentSymbols and editor.searchWorkspaceSymbols to find "
		+ "a place by name.";

	private readonly ILogger _logger;
	private readonly SampleStatusBar _statusBar;

	private CommandMcpServer? _server;

	/// <param name="logger">Receives the contained failures of the bridge.</param>
	/// <param name="statusBar">Receives what the bridge reports.</param>
	internal SampleAgentBridge(ILogger logger, SampleStatusBar statusBar)
	{
		_logger = logger;
		_statusBar = statusBar;
	}

	/// <summary>
	/// Asks the user whether an agent may run a command.
	/// </summary>
	/// <remarks>
	/// The question gives the title of the command, the name the agent's client gave itself, and a token that is canceled when the
	/// bridge stops waiting. The window sets it; until then, no agent runs a command.
	/// The bridge calls it on the UI thread, where the runner starts its handlers, one question at a time.
	/// </remarks>
	internal Func<string, string, CancellationToken, Task<bool>> ApproveAsync { get; set; } = (_, _, _) => Task.FromResult(false);

	/// <summary>Whether the bridge serves its pipe now.</summary>
	internal bool IsRunning => _server is not null;

	/// <summary>
	/// Whether an agent reaches a command through the bridge: every command of the catalog except the ones
	/// it must not run.
	/// </summary>
	internal static bool IsExposedToAgents(CommandDescriptor command) => !s_keptFromAgents.Contains(command.Id);

	/// <summary>
	/// Starts the agent bridge unless it runs, and reports in the status line when another window serves the name.
	/// </summary>
	/// <param name="runner">Runs the commands that an agent calls.</param>
	/// <param name="name">The name of the pipe.</param>
	internal void Start(CommandRunner runner, string name = PipeName)
	{
		if (_server is not null)
		{
			_statusBar.Report("The agent bridge is already running");
			return;
		}

		try
		{
			_server = CommandMcpServer.Start(
				name,
				runner,
				isExposed: IsExposedToAgents,
				options: new CommandMcpServerOptions { Instructions = AgentInstructions, ApproveAsync = AskAsync },
				logger: _logger
			);

			_statusBar.Report($"The agent bridge is running: an agent connects by starting this executable with {RelayArgument}");
		}
		catch (IOException exception)
		{
			_statusBar.Report(exception.Message);
		}
	}

	private async Task<CommandMcpApprovalDecision> AskAsync(CommandMcpApprovalRequest request, CancellationToken cancellationToken)
	{
		bool isAllowed = await ApproveAsync(request.Command.Title ?? request.Command.Id, request.ClientName, cancellationToken);
		return isAllowed ? CommandMcpApprovalDecision.AllowForSession : CommandMcpApprovalDecision.Refuse;
	}

	/// <summary>
	/// Writes the setup text of every common agent for the running bridge: a command line or a configuration
	/// entry each.
	/// </summary>
	/// <returns>
	/// The text, or <see langword="null"/> when the bridge does not run, because the text names the bridge that serves.
	/// </returns>
	internal string? DescribeSetup()
	{
		if (_server is not { } bridge)
			return null;

		var options = new CommandMcpAgentSnippetOptions { RelayArguments = [RelayArgument] };

		return string.Join(
			"\n\n",

			CommandMcpAgentSnippetFactory
				.Create(bridge, options)
				.Select((CommandMcpAgentSnippet snippet) => $"{snippet.Agent} - {snippet.Target}\n{snippet.Text}")
		);
	}

	/// <summary>Stops the agent bridge when it runs.</summary>
	internal async Task StopAsync()
	{
		if (_server is not { } bridge)
		{
			_statusBar.Report("The agent bridge is not running");
			return;
		}

		_server = null;
		await bridge.DisposeAsync();
		_statusBar.Report("The agent bridge stopped");
	}

	public async ValueTask DisposeAsync()
	{
		if (_server is { } bridge)
			await bridge.DisposeAsync();
	}
}
