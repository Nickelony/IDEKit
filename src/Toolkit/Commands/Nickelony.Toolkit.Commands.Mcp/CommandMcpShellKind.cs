namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Selects the quoting rules of the command lines that <see cref="CommandMcpAgentSnippetFactory"/> writes
/// for a terminal.
/// </summary>
/// <remarks>
/// The enum can grow as the factory learns the quoting of another shell, such as fish or nushell, so a host
/// that switches over it keeps a default branch.
/// </remarks>
public enum CommandMcpShellKind
{
	/// <summary>
	/// A POSIX shell such as <c>sh</c>, <c>bash</c> or <c>zsh</c>: a word with a special character is single-quoted.
	/// </summary>
	Posix = 1,

	/// <summary>
	/// PowerShell: a word with a special character is single-quoted, with each single quote doubled,
	/// the typographic single quotes included.
	/// </summary>
	PowerShell = 2,

	/// <summary>
	/// The Windows command prompt: a word with a special character or a percent sign is double-quoted.
	/// </summary>
	/// <remarks>
	/// The prompt expands a variable such as <c>%PATH%</c> inside the quotes too, and no quoting prevents it.
	/// </remarks>
	CommandPrompt = 3,
}
