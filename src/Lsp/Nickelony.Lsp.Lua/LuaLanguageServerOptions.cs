namespace Nickelony.Lsp.Lua;

/// <summary>Configures the LuaLS settings payload the provider sends for a workspace.</summary>
/// <remarks>
/// <para>
/// Additional library folders and disabled diagnostics are forwarded to LuaLS with blank entries dropped
/// and every remaining entry unchanged, so workspace-relative paths are resolved by LuaLS against the workspace folder.
/// A workspace can instead declare them in its own <c>.luarc.json</c>, which LuaLS re-reads on change.
/// </para>
/// <para>
/// Record equality compares <see cref="AdditionalLibraryFolders"/> and <see cref="DisabledDiagnosticCodes"/> by
/// reference, and each initializer stores its own copy of the list, so two instances that each set a list are not equal
/// even when both were built from the same source list.
/// </para>
/// </remarks>
public sealed record LuaLanguageServerOptions
{
	private string _runtimeVersion = "Lua 5.4";

	private IReadOnlyList<string> _additionalLibraryFolders = [];
	private IReadOnlyList<string> _disabledDiagnosticCodes = [];

	/// <summary>The shared default options instance.</summary>
	/// <remarks>
	/// The instance is shared by every profile created without explicit options, so it must be treated as immutable.
	/// Its list properties expose read-only snapshots.
	/// </remarks>
	public static LuaLanguageServerOptions Default { get; } = new();

	/// <summary>The Lua runtime version reported to LuaLS; defaults to <c>"Lua 5.4"</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
	public string RuntimeVersion
	{
		get => _runtimeVersion;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_runtimeVersion = value;
		}
	}

	/// <summary>The additional library folders forwarded to LuaLS; defaults to an empty list.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<string> AdditionalLibraryFolders
	{
		get => _additionalLibraryFolders;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_additionalLibraryFolders = [.. value];
		}
	}

	/// <summary>The codes of the diagnostics disabled in LuaLS, such as <c>unused-local</c>; defaults to an empty list.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<string> DisabledDiagnosticCodes
	{
		get => _disabledDiagnosticCodes;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_disabledDiagnosticCodes = [.. value];
		}
	}

	/// <summary>Whether semantic highlighting is enabled; defaults to <see langword="true"/>.</summary>
	public bool EnableSemanticHighlighting { get; init; } = true;

	/// <summary>Whether semantic annotation highlighting is enabled; defaults to <see langword="true"/>.</summary>
	public bool EnableSemanticAnnotationHighlighting { get; init; } = true;

	/// <summary>Whether semantic variable highlighting is enabled; defaults to <see langword="true"/>.</summary>
	public bool EnableSemanticVariableHighlighting { get; init; } = true;

	/// <summary>
	/// Whether semantic keyword highlighting is enabled; defaults to <see langword="false"/>,
	/// which mirrors the LuaLS default.
	/// </summary>
	public bool EnableSemanticKeywordHighlighting { get; init; }

	/// <summary>
	/// Whether LuaLS answers inlay hints, such as the names of parameters; defaults to <see langword="false"/>,
	/// which mirrors the LuaLS default.
	/// </summary>
	public bool EnableInlayHints { get; init; }

	/// <summary>
	/// Whether LuaLS answers code lenses, such as the number of references of a function;
	/// defaults to <see langword="false"/>, which mirrors the LuaLS default.
	/// </summary>
	public bool EnableCodeLenses { get; init; }
}
