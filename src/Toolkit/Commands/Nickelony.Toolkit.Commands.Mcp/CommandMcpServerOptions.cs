namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Carries the choices of a <see cref="CommandMcpServer"/> beyond the runner and the rule that picks the commands an agent reaches.</summary>
public sealed record CommandMcpServerOptions
{
	/// <summary>The options with every member at its default: no text of the host for the agent.</summary>
	public static CommandMcpServerOptions Default { get; } = new();

	/// <summary>Text for the agent about the application, such as what a coordinate means, or <see langword="null"/> for none.</summary>
	/// <remarks>The server appends it to its own instructions about the three tools, which every agent receives when it connects.</remarks>
	public string? Instructions { get; init; }
}
