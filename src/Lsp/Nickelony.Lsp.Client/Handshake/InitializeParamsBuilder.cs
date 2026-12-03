using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Builds the parameters of the initialize request for the configured workspace roots.</summary>
internal sealed class InitializeParamsBuilder
{
	private readonly WorkspaceRoots _roots;

	private readonly Func<IReadOnlyList<string>, object?> _initializationOptionsFactory;
	private readonly Func<IReadOnlyList<string>, object?> _clientCapabilitiesFactory;

	private readonly string? _locale;
	private readonly ClientInfoPayload? _clientInfo;
	private readonly ClientTraceState _traceLevel;
	private readonly Func<IReadOnlyList<string>, InitializeParams, InitializeParams> _initializeParametersFactory;

	private readonly LanguageServerClientHooks _hooks;

	private readonly ILogger _logger;
	private readonly bool _honorDynamicRegistration;

	/// <param name="roots">The workspace roots that the request advertises and that the providers receive.</param>
	/// <param name="initializationOptionsFactory">Supplies the host's initialization options for the roots.</param>
	/// <param name="clientCapabilitiesFactory">Supplies the host's client capabilities for the roots.</param>
	/// <param name="locale">The locale to send, or <see langword="null"/> to send none.</param>
	/// <param name="clientInfo">The client name and version to send, or <see langword="null"/> to send none.</param>
	/// <param name="traceLevel">
	/// The trace level to send, which the request leaves out while it is <see cref="TraceValue.Off"/>.
	/// </param>
	/// <param name="initializeParametersFactory">
	/// Receives the built parameters and returns the parameters to send.
	/// </param>
	/// <param name="hooks">
	/// The host hooks, whose presence decides the capabilities that the client handles itself.
	/// </param>
	/// <param name="logger">The logger for the payloads that cannot be sent as supplied.</param>
	/// <param name="honorDynamicRegistration">
	/// Whether the capabilities the client registers dynamically advertise <c>dynamicRegistration</c>.
	/// </param>
	internal InitializeParamsBuilder(
		WorkspaceRoots roots,
		Func<IReadOnlyList<string>, object?> initializationOptionsFactory,
		Func<IReadOnlyList<string>, object?> clientCapabilitiesFactory,
		string? locale,
		ClientInfoPayload? clientInfo,
		ClientTraceState traceLevel,
		Func<IReadOnlyList<string>, InitializeParams, InitializeParams> initializeParametersFactory,
		LanguageServerClientHooks hooks,
		ILogger logger,
		bool honorDynamicRegistration = false
	)
	{
		_roots = roots;
		_initializationOptionsFactory = initializationOptionsFactory;
		_clientCapabilitiesFactory = clientCapabilitiesFactory;
		_locale = locale;
		_clientInfo = clientInfo;
		_traceLevel = traceLevel;
		_initializeParametersFactory = initializeParametersFactory;
		_hooks = hooks;
		_logger = logger;
		_honorDynamicRegistration = honorDynamicRegistration;
	}

	/// <summary>Builds the initialize request payload for the configured workspace roots.</summary>
	/// <remarks>
	/// The initialization options are serialized with the protocol serializer options,
	/// which apply the lower-camel naming policy, so a host DTO with PascalCase members does not ship mixed
	/// casing next to the normalized client capabilities. The host's parameters factory runs last, and its capabilities
	/// are normalized again, whether it replaces them or edits them in place, so the factory cannot disable
	/// a capability rule the client enforces.
	/// </remarks>
	internal InitializeParams Build() => Build(_roots.Snapshot);

	/// <summary>Builds the initialize request payload for one snapshot of the workspace roots.</summary>
	/// <param name="roots">The roots to advertise, which the caller keeps to learn what the server was told.</param>
	/// <returns>The payload to send.</returns>
	/// <remarks>
	/// The roots can change while the handshake runs, so the payload reads this one snapshot throughout, and the host's
	/// factories see its paths.
	/// </remarks>
	internal InitializeParams Build(WorkspaceFoldersSnapshot roots)
	{
		var built = new InitializeParams(
			ProcessId: Environment.ProcessId,
			InitializationOptions: BuildInitializationOptionsPayload(roots.RootFolderPaths),
			RootUri: roots.Folders.Count > 0 ? roots.Folders[0].Uri : null,
			WorkspaceFolders: roots.Folders.Count > 0 ? roots.Folders : null,

			Capabilities: ClientCapabilitiesBuilder.Build(
				clientCapabilities: _clientCapabilitiesFactory(roots.RootFolderPaths),
				hooks: _hooks,
				logger: _logger,
				honorDynamicRegistration: _honorDynamicRegistration
			)
		)
		{
			Locale = _locale,
			ClientInfo = _clientInfo,
			Trace = _traceLevel.Value is TraceValue.Off ? null : _traceLevel.Value,
		};

		string capabilitiesBeforeFactory = built.Capabilities.ToJsonString();
		InitializeParams customized = _initializeParametersFactory(roots.RootFolderPaths, built);

		// The factory may have edited the capabilities it received in place, so the same object counts as unchanged only when its text is.
		bool capabilitiesUnchanged =
			ReferenceEquals(customized.Capabilities, built.Capabilities)
			&& string.Equals(built.Capabilities.ToJsonString(), capabilitiesBeforeFactory, StringComparison.Ordinal);

		return capabilitiesUnchanged
			? customized
			: customized with
			{
				Capabilities = ClientCapabilitiesBuilder.Build(
					clientCapabilities: customized.Capabilities,
					hooks: _hooks,
					logger: _logger,
					honorDynamicRegistration: _honorDynamicRegistration
				),
			};
	}

	/// <summary>
	/// Builds the initialization-options payload, normalizing member casing to the protocol's lower-camel convention.
	/// </summary>
	/// <returns>The normalized initialization options, or <see langword="null"/> when the host supplied none.</returns>
	private JsonNode? BuildInitializationOptionsPayload(IReadOnlyList<string> rootFolderPaths)
	{
		object? initializationOptions = _initializationOptionsFactory(rootFolderPaths);
		return initializationOptions is null ? null : JsonSerializer.SerializeToNode(initializationOptions, LspSerialization.ForPayloads());
	}
}
