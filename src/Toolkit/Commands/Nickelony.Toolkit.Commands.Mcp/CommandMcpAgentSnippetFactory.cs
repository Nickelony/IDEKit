using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Writes the setup text that each common agent needs to reach a running agent bridge through the relay
/// of its application.
/// </summary>
/// <remarks>
/// <para>
/// An agent starts an MCP server as a process, so each snippet names the executable and the arguments
/// of the relay and the name that the bridge serves: a command line for a terminal or an entry for the configuration
/// file of the agent. The text is built from the running <see cref="CommandMcpServer"/>, so a host that offers
/// it in a settings page or a log shows the name the bridge really has.
/// </para>
/// <para>
/// An agent may change its configuration format, so a client that rejects an entry sends the user to the documentation
/// of the agent. The set of agents grows with the package, so a host lists what <see cref="Create"/> returns
/// and never a fixed set.
/// </para>
/// </remarks>
public static partial class CommandMcpAgentSnippetFactory
{
	private static readonly JsonWriterOptions s_jsonWriterOptions = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Writes the snippets of every agent for the running bridge.</summary>
	/// <param name="server">The running bridge, whose name the entries carry.</param>
	/// <param name="options">
	/// The executable, the relay arguments and the shell,
	/// or <see langword="null"/> for <see cref="CommandMcpAgentSnippetOptions.Default"/>.
	/// </param>
	/// <returns>The snippets, each with the agent, where the text goes and the text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="server"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// <see cref="CommandMcpAgentSnippetOptions.ExecutablePath"/> is <see langword="null"/> and the running executable
	/// cannot be found.
	/// </exception>
	public static IReadOnlyList<CommandMcpAgentSnippet> Create(CommandMcpServer server, CommandMcpAgentSnippetOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(server);

		options ??= CommandMcpAgentSnippetOptions.Default;

		string name = server.Name;
		string executablePath = options.ExecutablePath ?? GetRunningExecutablePath();

		IReadOnlyList<string> arguments = options.RelayArguments;
		CommandMcpShellKind shell = options.Shell ?? (OperatingSystem.IsWindows() ? CommandMcpShellKind.PowerShell : CommandMcpShellKind.Posix);

		string commandLine =
			$"{QuoteWord(name, shell)} -- {string.Join(' ', new[] { executablePath }.Concat(arguments).Select(word => QuoteWord(word, shell)))}";

		string terminal = "Run in a terminal";

		return
		[
			new(Agent: "Claude Code", Target: terminal, Language: "shell", Text: $"claude mcp add {commandLine}"),

			new(
				Agent: "Claude Code",
				Target: ".mcp.json of the project",
				Language: "json",
				Text: WriteJson(container: "mcpServers", name, executablePath, arguments, includeType: false)
			),

			new(
				Agent: "Claude Desktop",
				Target: "claude_desktop_config.json",
				Language: "json",
				Text: WriteJson(container: "mcpServers", name, executablePath, arguments, includeType: false)
			),

			new(Agent: "Codex", Target: terminal, Language: "shell", Text: $"codex mcp add {commandLine}"),
			new(Agent: "Codex", Target: "~/.codex/config.toml", Language: "toml", Text: WriteToml(name, executablePath, arguments)),

			new(
				Agent: "VS Code",
				Target: ".vscode/mcp.json",
				Language: "json",
				Text: WriteJson(container: "servers", name, executablePath, arguments, includeType: true)
			),

			new(
				Agent: "Cursor",
				Target: ".cursor/mcp.json",
				Language: "json",
				Text: WriteJson(container: "mcpServers", name, executablePath, arguments, includeType: true)
			),

			new(
				Agent: "Gemini CLI",
				Target: "~/.gemini/settings.json",
				Language: "json",
				Text: WriteJson(container: "mcpServers", name, executablePath, arguments, includeType: false)
			),

			new(Agent: "OpenCode", Target: "opencode.json", Language: "json", Text: WriteOpenCode(name, executablePath, arguments)),
		];
	}

	// The executable of the process, or the application host beside the program when it runs through dotnet, which an agent cannot start by itself.
	private static string GetRunningExecutablePath()
	{
		string? path = Environment.ProcessPath;

		if (path is null || string.Equals(Path.GetFileNameWithoutExtension(path), "dotnet", StringComparison.OrdinalIgnoreCase))
		{
			string host = Path.Combine(
				AppContext.BaseDirectory,
				$"{Path.GetFileNameWithoutExtension(AppDomain.CurrentDomain.FriendlyName)}{(OperatingSystem.IsWindows() ? ".exe" : string.Empty)}"
			);

			path = File.Exists(host) ? host : null;
		}

		return path is null
			? throw new InvalidOperationException("The running executable cannot be found, so the options must name it.")
			: Path.GetFullPath(path);
	}

	// A word is quoted only when a shell would split or expand it, so a plain id and a plain path read as they are.
	private static string QuoteWord(string word, CommandMcpShellKind shell)
	{
		// The command prompt expands %NAME% in any word, so a word with a percent sign is quoted like the other words it would expand.
		if (
			word.Length > 0
			&& SafeWord().IsMatch(word)
			&& !(shell == CommandMcpShellKind.CommandPrompt && word.Contains('%', StringComparison.Ordinal))
		)
		{
			return word;
		}

		return shell switch
		{
			CommandMcpShellKind.Posix => $"'{word.Replace("'", "'\\''", StringComparison.Ordinal)}'",
			CommandMcpShellKind.PowerShell => $"'{DoubleSingleQuotes(word)}'",
			_ => $"\"{word.Replace("\"", "\\\"", StringComparison.Ordinal)}\"",
		};
	}

	// PowerShell reads the typographic single quotes as quote characters too, so a word that holds one doubles it as it doubles the ASCII quote.
	private static string DoubleSingleQuotes(string word)
	{
		var doubled = new StringBuilder(word.Length + 2);

		foreach (char character in word)
		{
			doubled.Append(character);

			if (character is '\'' or '‘' or '’' or '‚' or '‛')
				doubled.Append(character);
		}

		return doubled.ToString();
	}

	[GeneratedRegex("^[A-Za-z0-9_./:=@%+,-]+$")]
	private static partial Regex SafeWord();

	private static string WriteJson(string container, string name, string executablePath, IReadOnlyList<string> arguments, bool includeType)
	{
		return Write(writer =>
		{
			writer.WriteStartObject();
			writer.WriteStartObject(container);
			writer.WriteStartObject(name);

			if (includeType)
				writer.WriteString("type", "stdio");

			writer.WriteString("command", executablePath);
			writer.WriteStartArray("args");

			foreach (string argument in arguments)
				writer.WriteStringValue(argument);

			writer.WriteEndArray();

			writer.WriteEndObject();
			writer.WriteEndObject();
			writer.WriteEndObject();
		});
	}

	// OpenCode lists the executable and its arguments as one array, and keeps its servers under the servers object of mcp.
	private static string WriteOpenCode(string name, string executablePath, IReadOnlyList<string> arguments)
	{
		return Write(writer =>
		{
			writer.WriteStartObject();
			writer.WriteString("$schema", "https://opencode.ai/config.json");

			writer.WriteStartObject("mcp");
			writer.WriteStartObject("servers");
			writer.WriteStartObject(name);

			writer.WriteString("type", "local");
			writer.WriteStartArray("command");
			writer.WriteStringValue(executablePath);

			foreach (string argument in arguments)
				writer.WriteStringValue(argument);

			writer.WriteEndArray();

			writer.WriteEndObject();
			writer.WriteEndObject();
			writer.WriteEndObject();
			writer.WriteEndObject();
		});
	}

	private static string Write(Action<Utf8JsonWriter> write)
	{
		using var stream = new MemoryStream();

		using (var writer = new Utf8JsonWriter(stream, s_jsonWriterOptions))
			write(writer);

		return Encoding.UTF8.GetString(stream.ToArray()).ReplaceLineEndings("\n");
	}

	private static string WriteToml(string name, string executablePath, IReadOnlyList<string> arguments)
	{
		string key = BareKey().IsMatch(name) ? name : TomlString(name);
		return $"[mcp_servers.{key}]\ncommand = {TomlString(executablePath)}\nargs = [{string.Join(", ", arguments.Select(TomlString))}]";
	}

	[GeneratedRegex("^[A-Za-z0-9_-]+$")]
	private static partial Regex BareKey();

	// A basic TOML string: quotes and backslashes escaped, and every control character written as a unicode escape.
	private static string TomlString(string value)
	{
		StringBuilder text = new StringBuilder(value.Length + 2).Append('"');

		foreach (char character in value)
		{
			_ = character switch
			{
				'"' => text.Append("\\\""),
				'\\' => text.Append("\\\\"),
				< ' ' or '\u007f' => text.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}"),
				_ => text.Append(character),
			};
		}

		return text.Append('"').ToString();
	}
}
