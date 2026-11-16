namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>The setup text that one agent needs to start the relay of an application, and where it goes.</summary>
/// <param name="Agent">The name of the agent, such as <c>Claude Code</c>.</param>
/// <param name="Target">
/// Where the text goes, such as <c>Run in a terminal</c> or <c>.mcp.json of the project</c>.
/// </param>
/// <param name="Language">
/// The language of <paramref name="Text"/> for a code fence: <c>shell</c>, <c>json</c> or <c>toml</c>.
/// </param>
/// <param name="Text">The command line or the configuration entry, ready to paste.</param>
/// <remarks>
/// The formats belong to the agents and can change, so a host shows the text as a suggestion and the agent's
/// own documentation stays the authority.
/// </remarks>
public sealed record CommandMcpAgentSnippet(string Agent, string Target, string Language, string Text);
