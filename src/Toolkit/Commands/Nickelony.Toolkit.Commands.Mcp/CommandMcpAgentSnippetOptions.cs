namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Carries the choices of <see cref="CommandMcpAgentSnippetFactory"/>: the executable, the arguments of the relay
/// and the shell.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record CommandMcpAgentSnippetOptions
{
	private string? _executablePath;
	private IReadOnlyList<string> _relayArguments = ["--mcp-relay"];
	private CommandMcpShellKind? _shell;

	/// <summary>The options with the default of every option.</summary>
	public static CommandMcpAgentSnippetOptions Default { get; } = new();

	/// <summary>The executable an agent starts, or <see langword="null"/> for the running one.</summary>
	/// <exception cref="ArgumentException">The assigned value is empty or whitespace-only.</exception>
	/// <remarks>
	/// The running executable is <see cref="Environment.ProcessPath"/>, or the application host beside the program
	/// when the program runs through <c>dotnet</c>. A host that is packed or installed elsewhere than it runs
	/// from names the installed path.
	/// </remarks>
	public string? ExecutablePath
	{
		get => _executablePath;
		init
		{
			if (value is not null)
				ArgumentException.ThrowIfNullOrWhiteSpace(value);

			_executablePath = value;
		}
	}

	/// <summary>
	/// The arguments that make the executable relay to the running application; the default is <c>--mcp-relay</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value holds a <see langword="null"/> argument.</exception>
	/// <remarks>
	/// They are the flag that the entry point of the host checks before it creates
	/// a window and passes to <see cref="CommandMcpRelay.RunAsync(string, CancellationToken)"/>. The list may be empty
	/// for a host that relays without a flag.
	/// </remarks>
	public IReadOnlyList<string> RelayArguments
	{
		get => _relayArguments;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			foreach (string argument in value)
				ArgumentNullException.ThrowIfNull(argument, nameof(value));

			_relayArguments = [.. value];
		}
	}

	/// <summary>
	/// The quoting rules of the command lines, or <see langword="null"/> for PowerShell on Windows and a POSIX
	/// shell elsewhere.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined member.</exception>
	public CommandMcpShellKind? Shell
	{
		get => _shell;
		init
		{
			if (value is { } shell && !Enum.IsDefined(shell))
				throw new ArgumentOutOfRangeException(nameof(value), value, "The shell must be a defined value.");

			_shell = value;
		}
	}
}
