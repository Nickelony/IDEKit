using System.IO;
using Nickelony.Lsp.Provider;

namespace Nickelony.Samples;

/// <summary>
/// The servers the sample starts, each named by an environment variable so that the build and the tests never need one.
/// </summary>
/// <param name="LuaServerPath">
/// The path of the Lua language server executable or of a LuaLS <c>.zip</c> archive, or <see langword="null"/> to use
/// the in-process providers.
/// </param>
/// <param name="RoslynServerPath">
/// The path of the Roslyn language server executable, or <see langword="null"/> to leave the C# and Visual Basic files
/// without language features.
/// </param>
/// <param name="StartsAgentBridge">Whether the agent bridge starts with the window.</param>
/// <param name="ServerTrace">
/// The trace level the language servers start with, whose messages the Output tab shows.
/// </param>
internal sealed record SampleServerOptions(
	string? LuaServerPath,
	string? RoslynServerPath,
	bool StartsAgentBridge = false,
	ServerTraceMode ServerTrace = ServerTraceMode.Off
)
{
	internal const string LuaVariable = "NICKELONY_SAMPLE_LUA_SERVER";
	internal const string RoslynVariable = "NICKELONY_SAMPLE_ROSLYN_SERVER";
	internal const string AgentBridgeVariable = "NICKELONY_SAMPLE_AGENT_BRIDGE";
	internal const string ServerTraceVariable = "NICKELONY_SAMPLE_SERVER_TRACE";
	internal const string TokenDelayVariable = "NICKELONY_SAMPLE_TOKEN_DELAY_MS";

	// The Lua integration tests read their archive from this variable, so one setting serves both.
	internal const string LuaArchiveVariable = "NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE";

	private const string RoslynExecutableName = "Microsoft.CodeAnalysis.LanguageServer.exe";
	private const string VisualBasicAssemblyName = "Microsoft.CodeAnalysis.VisualBasic.dll";

	/// <summary>No language server: the in-process providers answer.</summary>
	internal static SampleServerOptions Default { get; } = new(null, null);

	/// <summary>Reads the options from the environment, treating an unset or blank variable as no server.</summary>
	/// <remarks>
	/// The trace variable names a level, <c>messages</c> or <c>verbose</c>; any other value leaves the trace off.
	/// </remarks>
	internal static SampleServerOptions FromEnvironment()
	{
		return new(
			LuaServerPath: Read(LuaVariable) ?? Read(LuaArchiveVariable),
			RoslynServerPath: Read(RoslynVariable),
			StartsAgentBridge: Read(AgentBridgeVariable) is not null,

			ServerTrace: Enum.TryParse(Read(ServerTraceVariable), ignoreCase: true, out ServerTraceMode trace) && Enum.IsDefined(trace)
				? trace
				: ServerTraceMode.Off
		);
	}

	/// <summary>
	/// Reads how long the in-process semantic-token source takes to answer, which plays a slow language server.
	/// </summary>
	/// <remarks>
	/// The delay is the number of milliseconds that the token delay variable names; an unset, blank or invalid value
	/// answers at once.
	/// </remarks>
	internal static TimeSpan ReadTokenDelay() =>
		int.TryParse(Read(TokenDelayVariable), out int milliseconds) && milliseconds > 0 ? TimeSpan.FromMilliseconds(milliseconds) : TimeSpan.Zero;

	/// <summary>
	/// Finds the Roslyn language server that the C# extension of Visual Studio Code installs,
	/// or returns <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The newest extension wins; the file picker of the Language menu starts there, so trying Roslyn takes
	/// no download.
	/// </remarks>
	internal static string? FindInstalledRoslynServer()
	{
		string extensions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vscode", "extensions");

		if (!Directory.Exists(extensions))
			return null;

		return Directory
			.EnumerateDirectories(extensions, "ms-dotnettools.csharp-*")
			.Select(extension => Path.Combine(extension, ".roslyn", RoslynExecutableName))
			.Where(File.Exists)
			.OrderDescending(StringComparer.OrdinalIgnoreCase)
			.FirstOrDefault();
	}

	/// <summary>
	/// Whether a build of the Roslyn server carries Visual Basic, which the build that Visual Studio Code installs
	/// leaves out.
	/// </summary>
	internal static bool ServesVisualBasic(string roslynServerPath) =>
		Path.GetDirectoryName(Path.GetFullPath(roslynServerPath)) is { } folder && File.Exists(Path.Combine(folder, VisualBasicAssemblyName));

	private static string? Read(string name)
	{
		string? value = Environment.GetEnvironmentVariable(name);
		return string.IsNullOrWhiteSpace(value) ? null : value;
	}
}
