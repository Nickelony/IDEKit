namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>The answer of a tool call: text for the agent to read, and whether the call failed.</summary>
/// <param name="Text">
/// The text the agent reads. A failure starts with a word that names its outcome, as the built-in tools do.
/// </param>
/// <param name="IsError">
/// <see langword="true"/> when the call failed, which a client shows to the agent as an error.
/// </param>
public sealed record CommandMcpToolResult(string Text, bool IsError = false);
