namespace Nickelony.Lsp.Lua;

/// <summary>
/// Describes the workspace file patterns and configuration file names the Lua profile mirrors to the language server.
/// </summary>
internal static class WorkspaceConventions
{
	internal const string ConfigurationFilePrefix = ".luarc.";

	internal const string ConfigurationFilePattern = ConfigurationFilePrefix + "*";

	internal const string FilePattern = "*.lua";

	/// <summary>
	/// The watch specifications mirrored to the language server: every Lua file in the workspace tree and every LuaLS
	/// configuration file in the workspace root.
	/// </summary>
	/// <remarks>
	/// Configuration files are watched in the workspace root only; every <c>*.lua</c> file is watched recursively
	/// because LuaLS analyzes the whole tree.
	/// </remarks>
	internal static IReadOnlyList<FileWatchSpecification> WatchSpecifications { get; } =
	[
		new FileWatchSpecification(FilePattern, IncludeSubdirectories: true),
		new FileWatchSpecification(ConfigurationFilePattern, IncludeSubdirectories: false),
	];

	/// <summary>The file names whose change refreshes the language-server settings.</summary>
	/// <remarks>
	/// Only the <c>.json</c> and <c>.jsonc</c> extensions are named, so a sidecar such as <c>.luarc.json.bak</c>
	/// or an editor backup like <c>.luarc.json~</c> does not trigger a settings refresh. The provider compares a name
	/// under the file case rule of its document identity and accepts it in any directory, while the root-only watch
	/// specification decides which paths reach it.
	/// </remarks>
	internal static IReadOnlyList<string> ConfigurationFileNames { get; } = [ConfigurationFilePrefix + "json", ConfigurationFilePrefix + "jsonc"];
}
