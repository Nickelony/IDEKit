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
}
