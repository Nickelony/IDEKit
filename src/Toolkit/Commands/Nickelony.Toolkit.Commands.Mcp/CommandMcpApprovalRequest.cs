using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>The question the bridge puts to the host before it runs a command for an agent.</summary>
/// <param name="Command">The command the agent asked to run.</param>
/// <param name="Arguments">The arguments the agent sent, or <see langword="null"/> when it sent none.</param>
/// <param name="ClientName">
/// The name the agent's MCP client gave itself when it connected, or an empty string when it gave none. The client states
/// it and nothing verifies it, so a host shows it as the claim of the client and never as proof of who is asking.
/// </param>
/// <remarks>
/// The bridge asks once for each command and session. A later call for the same command in the same session runs without asking
/// while the person's approval holds, whatever its arguments, so the arguments here are those of the call that raised the question.
/// </remarks>
public sealed record CommandMcpApprovalRequest(CommandDescriptor Command, JsonElement? Arguments, string ClientName);
