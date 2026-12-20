using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>The question the bridge puts to the host before it runs a command for an agent.</summary>
/// <remarks>
/// The bridge asks once for each command and session
/// when the host answers <see cref="CommandMcpApprovalDecision.AllowForSession"/>. A later call for the same command
/// in the same session runs without asking while that approval holds, whatever its arguments, so the arguments
/// here are those of the call that raised the question.
/// </remarks>
public sealed record CommandMcpApprovalRequest
{
	/// <summary>The command the agent asked to run.</summary>
	public required CommandDescriptor Command { get; init; }

	/// <summary>The arguments the agent sent, or <see langword="null"/> when it sent none.</summary>
	public JsonElement? Arguments { get; init; }

	/// <summary>
	/// The name the agent's MCP client gave itself when it connected, or an empty string when it gave none.
	/// </summary>
	/// <remarks>
	/// The client states it and nothing verifies it, so a host shows it as the claim of the client and never as proof
	/// of who is asking.
	/// </remarks>
	public string ClientName { get; init; } = string.Empty;

	/// <summary>
	/// The batch that holds the command, or <see langword="null"/> when the agent asked to run the command on its own.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The bridge asks about each command of a batch before the first runs, so a host can show every command of
	/// <see cref="CommandBatchRequest.Runs"/> beside the one it asks about, and say when
	/// <see cref="CommandBatchRequest.Preview"/> means that the batch is taken back once it ran. A command that is already
	/// allowed for the session raises no question, even inside a batch.
	/// </para>
	/// <para>
	/// Calls for the same command share one question, so a command of a batch can be covered by a question that a call
	/// of its own raised a moment before, and that question shows <see langword="null"/> here. An allow-once answer to it
	/// covers the command of the batch only when the arguments are the same.
	/// </para>
	/// </remarks>
	public CommandBatchRequest? Batch { get; init; }
}
