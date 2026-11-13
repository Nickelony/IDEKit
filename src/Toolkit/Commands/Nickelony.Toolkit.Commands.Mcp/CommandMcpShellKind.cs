namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Selects the quoting rules of the command lines that <see cref="CommandMcpAgentSnippetFactory"/> writes for a terminal.</summary>
public enum CommandMcpShellKind
{
	/// <summary>A POSIX shell such as <c>sh</c>, <c>bash</c> or <c>zsh</c>: a word with a special character is single-quoted.</summary>
	Posix = 1,

	/// <summary>PowerShell: a word with a special character is single-quoted, with a quote doubled.</summary>
	PowerShell = 2,

	/// <summary>The Windows command prompt: a word with a special character is double-quoted.</summary>
	CommandPrompt = 3,
}
