using Nickelony.CodeKit.Text.Identifiers;

namespace Nickelony.Lsp.Lua;

/// <summary>
/// Creates the profile that makes <see cref="LanguageServerFeatureProvider"/> serve Lua through LuaLS.
/// </summary>
/// <remarks>
/// The provider owns
/// the language-server client that it creates and the workspace watcher the framework creates; see the repository's
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md">consumer integration guide</see>
/// for the construction, disposal, and threading contract.
/// </remarks>
public static class LuaLanguageServerProfileFactory
{
	// The Lua fallback message, and a word rule that extends the shared identifier rule with '.', ':', ''' and '"', so Lua member accesses and
	// quoted names resolve as one selectable run.
	private static readonly DiagnosticMappingPolicy s_diagnosticMappingPolicy = new()
	{
		UnknownMessage = "Unknown Lua diagnostic.",

		WordCharacters = IdentifierCharacterPolicy.Create(static character =>
			IdentifierCharacterPolicy.Default.IsPartCharacter(character) || character is '.' or ':' or '\'' or '"'
		),
	};

	// The initialization options are fixed, and each comment says why its value is set.
	private static readonly object s_initializationOptions = new
	{
		// False because the client has no handler for the $/command notification that LuaLS sends to change the configuration.
		changeConfiguration = false,
		// False because true makes LuaLS write the links of its hover documentation as command: links that only the Visual
		// Studio Code extension runs; false links the Lua manual over http.
		viewDocument = false,
		// LuaLS keeps its own plugin-trust checks, instead of taking an assertion from a library that cannot present or answer
		// a trust prompt.
		trustByClient = false,
		// False because LuaLS then serves full semantic-token requests next to range requests. True leaves it with range requests
		// alone, so a host that asks for no range gets no tokens.
		useSemanticByRange = false,
	};

	/// <summary>The client capabilities LuaLS needs beyond the shared baseline.</summary>
	/// <remarks>
	/// The advertised code-action kinds mirror the kinds LuaLS itself serves.
	/// The provider maps kinds as opaque strings, so the set only bounds which literal code actions LuaLS may return.
	/// The <c>global</c> semantic-token modifier extends the LSP modifier set in lua-language-server, so this package
	/// declares it instead of the shared token vocabulary.
	/// </remarks>
	internal static LanguageServerClientCapabilitiesOptions ClientCapabilities { get; } =
		LanguageServerClientCapabilitiesOptions.Default with
		{
			CodeActionKinds = ["", "quickfix", "refactor.rewrite", "refactor.extract"],
			ExtraSemanticTokenModifiers = ["global"],
		};

	/// <summary>Creates the Lua profile.</summary>
	/// <param name="options">
	/// The LuaLS settings overrides to apply for this workspace, or <see langword="null"/> for the defaults.
	/// </param>
	/// <returns>
	/// A profile whose watch specifications mirror every Lua file and the LuaLS configuration files. The options apply
	/// to a client that the provider creates itself, not to one that the host supplies.
	/// </returns>
	/// <remarks>
	/// The profile keeps the default <see cref="LanguageServerProfile.DocumentSchemes"/>, so the provider serves
	/// <c>file</c> documents only and no <c>untitled</c> or other document reaches LuaLS; the server is not verified
	/// against a document that is not a file.
	/// </remarks>
	public static LanguageServerProfile Create(LuaLanguageServerOptions? options = null)
	{
		LuaLanguageServerOptions luaOptions = options ?? LuaLanguageServerOptions.Default;

		return new LanguageServerProfile
		{
			LanguageId = "lua",
			LanguageDisplayName = "Lua",
			ServerDisplayName = "Lua language server",
			WatchSpecifications = WorkspaceConventions.WatchSpecifications,
			ConfigurationFileNames = WorkspaceConventions.ConfigurationFileNames,
			DiagnosticMappingPolicy = s_diagnosticMappingPolicy,
			ClientCapabilities = ClientCapabilities,
			// LuaLS has no request that only answers, so the probe is the reserved unknown request, which every server must
			// answer with an error.
			ResponsivenessProbe = ResponsivenessProbe.UnknownRequest,

			Hooks = new LanguageServerProfileHooks
			{
				SettingsFactory = () => SettingsBuilder.Build(luaOptions),
				InitializationOptionsFactory = static () => s_initializationOptions,
			},
		};
	}
}
