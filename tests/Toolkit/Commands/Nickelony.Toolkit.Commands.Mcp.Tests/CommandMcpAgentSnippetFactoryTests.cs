using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the setup text that each agent gets for a running bridge: the command lines, the JSON entries
/// and the TOML entry.
/// </summary>
[TestClass]
public sealed class CommandMcpAgentSnippetFactoryTests
{
	private const string Executable = @"C:\Program Files\Rooms\Rooms.exe";

	private static CommandMcpAgentSnippetOptions Options(CommandMcpShellKind shell = CommandMcpShellKind.PowerShell, string executable = Executable)
	{
		return new() { ExecutablePath = executable, Shell = shell };
	}

	private static CommandMcpAgentSnippet Find(IReadOnlyList<CommandMcpAgentSnippet> snippets, string agent, string target) =>
		snippets.Single(snippet => snippet.Agent == agent && snippet.Target == target);

	[TestMethod]
	public async Task Create_NamesTheServerAndTheRelayOfTheRunningBridge()
	{
		await using var host = McpTestHost.Start([]);

		IReadOnlyList<CommandMcpAgentSnippet> snippets = CommandMcpAgentSnippetFactory.Create(host.Server, Options());

		Assert.AreEqual(host.Name, host.Server.Name);

		Assert.IsTrue(
			snippets.All(snippet =>
				snippet.Text.Contains(host.Name, StringComparison.Ordinal) && snippet.Text.Contains("--mcp-relay", StringComparison.Ordinal)
			)
		);
	}

	[TestMethod]
	public async Task Create_ListsEachAgentWithItsTargetAndLanguage()
	{
		await using var host = McpTestHost.Start([]);

		IReadOnlyList<CommandMcpAgentSnippet> snippets = CommandMcpAgentSnippetFactory.Create(host.Server, Options());

		Assert.AreSequenceEqual(
			[
				("Claude Code", "Run in a terminal", "shell"),
				("Claude Code", ".mcp.json of the project", "json"),
				("Claude Desktop", "claude_desktop_config.json", "json"),
				("Codex", "Run in a terminal", "shell"),
				("Codex", "~/.codex/config.toml", "toml"),
				("VS Code", ".vscode/mcp.json", "json"),
				("Cursor", ".cursor/mcp.json", "json"),
				("Gemini CLI", "~/.gemini/settings.json", "json"),
				("OpenCode", "opencode.json", "json"),
			],

			snippets.Select(snippet => (snippet.Agent, snippet.Target, snippet.Language))
		);
	}

	[TestMethod]
	[DataRow(CommandMcpShellKind.PowerShell, "claude mcp add my-app -- 'C:\\Program Files\\Rooms\\Rooms.exe' --mcp-relay")]
	[DataRow(CommandMcpShellKind.Posix, "claude mcp add my-app -- 'C:\\Program Files\\Rooms\\Rooms.exe' --mcp-relay")]
	[DataRow(CommandMcpShellKind.CommandPrompt, "claude mcp add my-app -- \"C:\\Program Files\\Rooms\\Rooms.exe\" --mcp-relay")]
	public async Task Create_TheCommandLine_QuotesTheExecutableForTheShell(CommandMcpShellKind shell, string expected)
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options(shell)), "Claude Code", "Run in a terminal");

		Assert.AreEqual(expected, snippet.Text);
	}

	[TestMethod]
	[DataRow(CommandMcpShellKind.Posix, "/opt/it's here/Rooms", "claude mcp add my-app -- '/opt/it'\\''s here/Rooms' --mcp-relay")]
	[DataRow(CommandMcpShellKind.PowerShell, "/opt/it's here/Rooms", "claude mcp add my-app -- '/opt/it''s here/Rooms' --mcp-relay")]
	[DataRow(CommandMcpShellKind.PowerShell, "/opt/it’s here/Rooms", "claude mcp add my-app -- '/opt/it’’s here/Rooms' --mcp-relay")]
	[DataRow(CommandMcpShellKind.PowerShell, "/opt/‘here’/Rooms", "claude mcp add my-app -- '/opt/‘‘here’’/Rooms' --mcp-relay")]
	[DataRow(CommandMcpShellKind.CommandPrompt, "%APPDATA%\\Rooms.exe", "claude mcp add my-app -- \"%APPDATA%\\Rooms.exe\" --mcp-relay")]
	[DataRow(CommandMcpShellKind.Posix, "%APPDATA%/Rooms", "claude mcp add my-app -- %APPDATA%/Rooms --mcp-relay")]
	[DataRow(CommandMcpShellKind.Posix, "/usr/local/bin/rooms", "claude mcp add my-app -- /usr/local/bin/rooms --mcp-relay")]
	public async Task Create_TheCommandLine_QuotesAWordOnlyWhenAShellWouldSplitIt(CommandMcpShellKind shell, string executable, string expected)
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(
			CommandMcpAgentSnippetFactory.Create(host.Server, Options(shell, executable)),
			"Claude Code",
			"Run in a terminal"
		);

		Assert.AreEqual(expected, snippet.Text);
	}

	[TestMethod]
	public async Task Create_CodexCommandLine_UsesTheSameWords()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options()), "Codex", "Run in a terminal");

		Assert.AreEqual("codex mcp add my-app -- 'C:\\Program Files\\Rooms\\Rooms.exe' --mcp-relay", snippet.Text);
	}

	[TestMethod]
	public async Task Create_TheMcpJson_IsTheEntryOfMcpServersWithTheCommandAndTheArguments()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(
			CommandMcpAgentSnippetFactory.Create(host.Server, Options()),
			"Claude Code",
			".mcp.json of the project"
		);

		Assert.AreEqual(
			"{\n  \"mcpServers\": {\n    \"my-app\": {\n      \"command\": \"C:\\\\Program Files\\\\Rooms\\\\Rooms.exe\",\n      \"args\": [\n        \"--mcp-relay\"\n      ]\n    }\n  }\n}",
			snippet.Text
		);

		using var document = JsonDocument.Parse(snippet.Text);

		Assert.AreEqual(Executable, document.RootElement.GetProperty("mcpServers").GetProperty("my-app").GetProperty("command").GetString());
	}

	[TestMethod]
	public async Task Create_AgentsThatShareTheMcpServersShape_GetTheSameText()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		IReadOnlyList<CommandMcpAgentSnippet> snippets = CommandMcpAgentSnippetFactory.Create(host.Server, Options());
		string expected = Find(snippets, "Claude Code", ".mcp.json of the project").Text;

		Assert.AreEqual(expected, Find(snippets, "Claude Desktop", "claude_desktop_config.json").Text);
		Assert.AreEqual(expected, Find(snippets, "Gemini CLI", "~/.gemini/settings.json").Text);
	}

	[TestMethod]
	public async Task Create_Cursor_NamesMcpServersWithTheStdioType()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options()), "Cursor", ".cursor/mcp.json");

		using var document = JsonDocument.Parse(snippet.Text);
		JsonElement entry = document.RootElement.GetProperty("mcpServers").GetProperty("my-app");

		Assert.AreEqual("stdio", entry.GetProperty("type").GetString());
		Assert.AreEqual(Executable, entry.GetProperty("command").GetString());
		Assert.AreSequenceEqual(["--mcp-relay"], entry.GetProperty("args").EnumerateArray().Select(item => item.GetString()));
	}

	[TestMethod]
	public async Task Create_VsCode_NamesTheServersAndTheStdioType()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options()), "VS Code", ".vscode/mcp.json");

		using var document = JsonDocument.Parse(snippet.Text);
		JsonElement entry = document.RootElement.GetProperty("servers").GetProperty("my-app");

		Assert.AreEqual("stdio", entry.GetProperty("type").GetString());
		Assert.AreEqual(Executable, entry.GetProperty("command").GetString());
		Assert.AreEqual("--mcp-relay", entry.GetProperty("args")[0].GetString());
	}

	[TestMethod]
	public async Task Create_OpenCode_ListsTheExecutableAndTheArgumentsAsOneArrayUnderMcpServers()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options()), "OpenCode", "opencode.json");

		using var document = JsonDocument.Parse(snippet.Text);
		JsonElement mcp = document.RootElement.GetProperty("mcp");

		JsonElement entry = mcp.GetProperty("servers").GetProperty("my-app");

		Assert.AreEqual("https://opencode.ai/config.json", document.RootElement.GetProperty("$schema").GetString());
		Assert.AreSequenceEqual(["servers"], mcp.EnumerateObject().Select(property => property.Name));
		Assert.AreEqual("local", entry.GetProperty("type").GetString());
		Assert.AreSequenceEqual([Executable, "--mcp-relay"], entry.GetProperty("command").EnumerateArray().Select(item => item.GetString()));
		Assert.AreSequenceEqual(["type", "command"], entry.EnumerateObject().Select(property => property.Name));
	}

	[TestMethod]
	public async Task Create_TheTomlEntry_EscapesTheStringsAndQuotesAKeyThatHoldsADot()
	{
		await using var host = McpTestHost.Start([], name: "my.app");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options()), "Codex", "~/.codex/config.toml");

		Assert.AreEqual("[mcp_servers.\"my.app\"]\ncommand = \"C:\\\\Program Files\\\\Rooms\\\\Rooms.exe\"\nargs = [\"--mcp-relay\"]", snippet.Text);
	}

	[TestMethod]
	public async Task Create_TheTomlEntry_WritesAControlCharacterAsAUnicodeEscape()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippetOptions options = Options() with { RelayArguments = ["a\tb\"c"] };

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, options), "Codex", "~/.codex/config.toml");

		Assert.Contains("args = [\"a\\u0009b\\\"c\"]", snippet.Text);
	}

	[TestMethod]
	public async Task Create_TheTomlEntry_LeavesAPlainKeyBare()
	{
		await using var host = McpTestHost.Start([], name: "my_app-2");

		CommandMcpAgentSnippet snippet = Find(CommandMcpAgentSnippetFactory.Create(host.Server, Options()), "Codex", "~/.codex/config.toml");

		Assert.StartsWith("[mcp_servers.my_app-2]\n", snippet.Text);
	}

	[TestMethod]
	public async Task Create_RelayArguments_TakeTheListOfTheOptions()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippetOptions options = Options() with { RelayArguments = ["--mcp", "--quiet mode"] };
		IReadOnlyList<CommandMcpAgentSnippet> snippets = CommandMcpAgentSnippetFactory.Create(host.Server, options);

		Assert.AreEqual(
			"claude mcp add my-app -- 'C:\\Program Files\\Rooms\\Rooms.exe' --mcp '--quiet mode'",
			Find(snippets, "Claude Code", "Run in a terminal").Text
		);

		Assert.Contains("args = [\"--mcp\", \"--quiet mode\"]", Find(snippets, "Codex", "~/.codex/config.toml").Text);
	}

	[TestMethod]
	public async Task Create_NoRelayArguments_WritesAnEmptyList()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		CommandMcpAgentSnippetOptions options = Options() with { RelayArguments = [] };
		IReadOnlyList<CommandMcpAgentSnippet> snippets = CommandMcpAgentSnippetFactory.Create(host.Server, options);

		Assert.AreEqual("claude mcp add my-app -- 'C:\\Program Files\\Rooms\\Rooms.exe'", Find(snippets, "Claude Code", "Run in a terminal").Text);
		Assert.Contains("args = []", Find(snippets, "Codex", "~/.codex/config.toml").Text);
	}

	[TestMethod]
	public async Task Create_WithNoOptions_NamesTheRunningExecutable()
	{
		await using var host = McpTestHost.Start([], name: "my-app");

		IReadOnlyList<CommandMcpAgentSnippet> snippets = CommandMcpAgentSnippetFactory.Create(host.Server);

		using var document = JsonDocument.Parse(Find(snippets, "Claude Code", ".mcp.json of the project").Text);
		string? command = document.RootElement.GetProperty("mcpServers").GetProperty("my-app").GetProperty("command").GetString();

		Assert.IsTrue(Path.IsPathRooted(command));
	}

	[TestMethod]
	public void Create_NullServer_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => CommandMcpAgentSnippetFactory.Create(null!));

	[TestMethod]
	public void TheOptions_ValidateEachMember()
	{
		Assert.ThrowsExactly<ArgumentException>(() => _ = new CommandMcpAgentSnippetOptions { ExecutablePath = " " });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new CommandMcpAgentSnippetOptions { RelayArguments = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new CommandMcpAgentSnippetOptions { RelayArguments = ["a", null!] });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new CommandMcpAgentSnippetOptions { Shell = (CommandMcpShellKind)9 });

		Assert.IsNull(CommandMcpAgentSnippetOptions.Default.ExecutablePath);
		Assert.IsNull(CommandMcpAgentSnippetOptions.Default.Shell);
		Assert.AreSequenceEqual(["--mcp-relay"], CommandMcpAgentSnippetOptions.Default.RelayArguments);
	}

	[TestMethod]
	[DataRow(CommandMcpShellKind.Posix, 1)]
	[DataRow(CommandMcpShellKind.PowerShell, 2)]
	[DataRow(CommandMcpShellKind.CommandPrompt, 3)]
	public void TheShellKinds_KeepTheirValues(CommandMcpShellKind shell, int expected) => Assert.AreEqual(expected, (int)shell);
}
