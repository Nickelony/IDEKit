using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// One call of an agent to a tool that a host added to the bridge, with the means to run the commands the agent
/// may reach.
/// </summary>
/// <remarks>
/// A command that the handler runs through this context goes through the policy of the bridge,
/// as a <c>run_command</c> call does: the rule of the host that exposes the command, the refusal of interactive
/// commands and presets, the approval of the user, and the turn of the actions. The runner reports
/// the run through <see cref="CommandRunner.CommandRunCompleted"/>. A client that sent a progress token receives the
/// notices of a command that waits for the user or for the turn of the actions, as it does for <c>run_command</c>.
/// </remarks>
public sealed class CommandMcpToolContext
{
	private readonly Func<IReadOnlyList<CommandDescriptor>> _listCommands;
	private readonly Func<string, JsonElement?, CancellationToken, Task<CommandMcpToolResult>> _runCommandAsync;
	private readonly Func<string, JsonElement?, CancellationToken, Task<CommandMcpToolResult?>> _ensureApprovedAsync;

	internal CommandMcpToolContext(
		JsonElement arguments,
		Func<IReadOnlyList<CommandDescriptor>> listCommands,
		Func<string, JsonElement?, CancellationToken, Task<CommandMcpToolResult>> runCommandAsync,
		Func<string, JsonElement?, CancellationToken, Task<CommandMcpToolResult?>> ensureApprovedAsync
	)
	{
		Arguments = arguments;

		_listCommands = listCommands;
		_runCommandAsync = runCommandAsync;
		_ensureApprovedAsync = ensureApprovedAsync;
	}

	/// <summary>The arguments the agent sent, as a JSON object that matches the input schema of the tool.</summary>
	public JsonElement Arguments { get; }

	/// <summary>
	/// The commands the agent can run: those the rule of the host exposes, without the interactive commands
	/// and the presets.
	/// </summary>
	public IReadOnlyList<CommandDescriptor> GetCommands() => _listCommands();

	/// <summary>Runs a command for the agent through the policy of the bridge.</summary>
	/// <param name="commandId">The id of the command.</param>
	/// <param name="arguments">
	/// The arguments of the command as a JSON object, or <see langword="null"/> to send none.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	/// <returns>
	/// The answer of the command as JSON text, or an error whose text starts with its outcome,
	/// such as <c>NotFound</c>, <c>InvalidArguments</c>, <c>Unavailable</c>, <c>Failed</c> or <c>Refused</c>.
	/// An attachment of the run is left out.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	public Task<CommandMcpToolResult> RunCommandAsync(string commandId, JsonElement? arguments, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return _runCommandAsync(commandId, arguments, cancellationToken);
	}

	/// <summary>
	/// Asks the user to approve a command now, without running it, so a tool that bounds its own time can leave
	/// the wait for the answer out of that time.
	/// </summary>
	/// <param name="commandId">The id of the command.</param>
	/// <param name="arguments">
	/// The arguments of the call that raised the question, which the host shows, or <see langword="null"/> for none.
	/// </param>
	/// <param name="cancellationToken">A token that ends the wait.</param>
	/// <returns>
	/// <see langword="null"/> when the command
	/// is allowed or the host asks nobody; otherwise, the error the run answers: <c>NotFound</c> for a command
	/// the agent cannot reach, <c>Refused</c> for a refusal, a missing answer, an interactive command or a preset,
	/// or <c>Canceled</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An allowance for the session holds for the rest of it, so a later <see cref="RunCommandAsync"/>
	/// of the command asks nothing. An allow-once answer covers one <see cref="RunCommandAsync"/>
	/// of this tool call with the same command and arguments, which asks nothing, and the next
	/// tool call asks again. The question is the one <see cref="RunCommandAsync"/> would raise:
	/// concurrent calls share it, and a refusal starts the cooldown
	/// of <see cref="CommandMcpServerOptions.RefusalCooldown"/>.
	/// </remarks>
	public Task<CommandMcpToolResult?> EnsureApprovedAsync(string commandId, JsonElement? arguments, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return _ensureApprovedAsync(commandId, arguments, cancellationToken);
	}
}
