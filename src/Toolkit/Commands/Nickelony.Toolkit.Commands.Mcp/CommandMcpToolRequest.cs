using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>One call of an agent to a tool that a host added to the bridge, with the means to run the commands the agent may reach.</summary>
/// <remarks>
/// A command that the request runs goes through the policy of the bridge, as a <c>run_command</c> call does: the rule of the host
/// that exposes the command, the refusal of interactive commands and presets, the approval of the person, and the turn of the actions.
/// The runner reports the run through <see cref="CommandRunner.Ran"/>.
/// </remarks>
public sealed class CommandMcpToolRequest
{
	private readonly Func<IReadOnlyList<CommandDescriptor>> _listCommands;
	private readonly Func<string, JsonElement?, CancellationToken, Task<CommandMcpToolResult>> _runCommandAsync;

	internal CommandMcpToolRequest(
		JsonElement arguments,
		Func<IReadOnlyList<CommandDescriptor>> listCommands,
		Func<string, JsonElement?, CancellationToken, Task<CommandMcpToolResult>> runCommandAsync
	)
	{
		Arguments = arguments;

		_listCommands = listCommands;
		_runCommandAsync = runCommandAsync;
	}

	/// <summary>The arguments the agent sent, as a JSON object that matches the input schema of the tool.</summary>
	public JsonElement Arguments { get; }

	/// <summary>The commands the agent can run: those the rule of the host exposes, without the interactive commands and the presets.</summary>
	public IReadOnlyList<CommandDescriptor> GetCommands() => _listCommands();

	/// <summary>Runs a command for the agent through the policy of the bridge.</summary>
	/// <param name="id">The id of the command.</param>
	/// <param name="arguments">The arguments of the command as a JSON object, or <see langword="null"/> to send none.</param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	/// <returns>
	/// The answer of the command as JSON text, or an error whose text starts with its outcome,
	/// such as <c>NotFound</c>, <c>InvalidArguments</c>, <c>Unavailable</c>, <c>Failed</c> or <c>Refused</c>. An attachment of the run is left out.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
	public Task<CommandMcpToolResult> RunCommandAsync(string id, JsonElement? arguments, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		return _runCommandAsync(id, arguments, cancellationToken);
	}
}
