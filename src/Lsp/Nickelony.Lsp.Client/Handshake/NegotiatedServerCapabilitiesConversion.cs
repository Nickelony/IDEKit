using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Converts the initialize response into the negotiated server capabilities and rejects a server the client
/// cannot work with.
/// </summary>
internal static class NegotiatedServerCapabilitiesConversion
{
	private static readonly IReadOnlyList<string> s_emptyCapabilityList = Array.AsReadOnly<string>([]);

	/// <summary>Reads the server capabilities out of one initialize response.</summary>
	/// <param name="initializeResponse">The initialize response received from the server.</param>
	/// <returns>The capabilities the server stated.</returns>
	/// <exception cref="NotSupportedException">The initialize response has no server capabilities payload.</exception>
	internal static ServerCapabilities RequireCapabilities(InitializeResponse? initializeResponse)
	{
		return initializeResponse?.Capabilities
			?? throw new NotSupportedException("The initialize response did not contain a server capabilities payload.");
	}

	/// <summary>Reads the name and the version that a server stated about itself in one initialize response.</summary>
	/// <param name="initializeResponse">The initialize response received from the server.</param>
	/// <returns>
	/// The name and the version, each <see langword="null"/> when the server omitted it or stated it as anything but text.
	/// </returns>
	internal static (string? Name, string? Version) ReadServerInfo(InitializeResponse? initializeResponse)
	{
		if (initializeResponse?.ServerInfo is not { ValueKind: JsonValueKind.Object } serverInfo)
			return (null, null);

		return (ReadText(serverInfo, "name"), ReadText(serverInfo, "version"));
	}

	private static string? ReadText(JsonElement serverInfo, string propertyName)
	{
		return serverInfo.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	/// <summary>Converts the capabilities a server stated into the negotiated server capabilities.</summary>
	/// <param name="capabilities">The capabilities from the initialize response.</param>
	/// <param name="requireTextDocumentSynchronization">
	/// Whether the conversion fails when the server does not advertise full or incremental text synchronization.
	/// </param>
	/// <returns>The negotiated capabilities.</returns>
	/// <exception cref="NotSupportedException">
	/// The server selected a position encoding other than UTF-16, or did not advertise the text synchronization
	/// the client is configured to require.
	/// </exception>
	/// <remarks>
	/// A plain provider flag is <see langword="false"/> when the server did not advertise it; the object-derived
	/// flags (<c>completionItem/resolve</c>, <c>codeAction/resolve</c>, <c>textDocument/semanticTokens/full</c>)
	/// are <see langword="false"/> when their object form is absent.
	/// </remarks>
	internal static NegotiatedServerCapabilities Negotiate(ServerCapabilities capabilities, bool requireTextDocumentSynchronization)
	{
		if (
			capabilities.PositionEncoding is { Length: > 0 } positionEncoding
			&& !string.Equals(positionEncoding, "utf-16", StringComparison.OrdinalIgnoreCase)
		)
		{
			throw new NotSupportedException(
				$"The server selected position encoding '{positionEncoding}', which this client does not support; the client only implements UTF-16 positions."
			);
		}

		NegotiatedServerCapabilities negotiated = Read(capabilities);

		if (negotiated.TextDocumentSyncKind == TextDocumentSyncKind.None && requireTextDocumentSynchronization)
		{
			throw new NotSupportedException(
				"The server did not advertise full or incremental text synchronization, which the client is configured to require."
			);
		}

		return negotiated;
	}

	// The first trigger character comes first, then the further ones; an empty or repeated entry is left out.
	private static IReadOnlyList<string> ReadOnTypeFormattingTriggerCharacters(DocumentOnTypeFormattingProviderCapability? capability)
	{
		if (capability is not { } provider || string.IsNullOrEmpty(provider.FirstTriggerCharacter))
			return s_emptyCapabilityList;

		IEnumerable<string> characters = new[] { provider.FirstTriggerCharacter }.Concat(provider.MoreTriggerCharacter ?? []);

		return Array.AsReadOnly(characters.Where(static character => !string.IsNullOrEmpty(character)).Distinct(StringComparer.Ordinal).ToArray());
	}

	/// <summary>Reads the filters of each file operation the server stated.</summary>
	/// <param name="fileOperations">
	/// The file operations of the server, or <see langword="null"/> when it stated none.
	/// </param>
	/// <returns>
	/// The filters, with an empty list for an operation the server did not state or stated without a filter.
	/// </returns>
	private static NegotiatedFileOperationCapabilities ReadFileOperations(FileOperationsCapability? fileOperations)
	{
		if (fileOperations is null)
			return NegotiatedFileOperationCapabilities.None;

		return new NegotiatedFileOperationCapabilities
		{
			DidCreate = FiltersOf(fileOperations.DidCreate),
			WillCreate = FiltersOf(fileOperations.WillCreate),
			DidRename = FiltersOf(fileOperations.DidRename),
			WillRename = FiltersOf(fileOperations.WillRename),
			DidDelete = FiltersOf(fileOperations.DidDelete),
			WillDelete = FiltersOf(fileOperations.WillDelete),
		};
	}

	private static FileOperationFilterPayload[] FiltersOf(FileOperationRegistrationOptionsPayload? registration) =>
		registration?.Filters is { } filters ? [.. filters.Where(static filter => !string.IsNullOrWhiteSpace(filter.Pattern.Glob))] : [];

	/// <summary>Reads the negotiated capabilities from the capabilities a server stated.</summary>
	/// <param name="capabilities">The server capabilities, including any that a dynamic registration overlaid.</param>
	/// <returns>The negotiated capabilities, whose registered watchers are empty.</returns>
	internal static NegotiatedServerCapabilities Read(ServerCapabilities capabilities)
	{
		IReadOnlyList<string> semanticTokenTypes = s_emptyCapabilityList;
		IReadOnlyList<string> semanticTokenModifiers = s_emptyCapabilityList;

		bool supportsSemanticTokensFull = false;
		bool supportsSemanticTokensDelta = false;
		bool supportsSemanticTokensRange = false;

		if (capabilities.SemanticTokensProvider is { } semanticTokensProvider)
		{
			supportsSemanticTokensFull = semanticTokensProvider.Full?.IsSupported == true;
			supportsSemanticTokensDelta = supportsSemanticTokensFull && semanticTokensProvider.Full?.Delta == true;
			supportsSemanticTokensRange = semanticTokensProvider.Range?.IsSupported == true;

			if (semanticTokensProvider.Legend is { } legend)
			{
				semanticTokenTypes = Array.AsReadOnly(legend.TokenTypes ?? []);
				semanticTokenModifiers = Array.AsReadOnly(legend.TokenModifiers ?? []);
			}
		}

		SaveOptionsPayload? save = capabilities.TextDocumentSync?.Save;

		// An absent textDocumentSync is the specification's default, None, which asks for neither the open nor the close.
		bool? openClose = capabilities.TextDocumentSync is { } sync ? sync.OpenClose : false;

		return new NegotiatedServerCapabilities
		{
			TextDocumentSyncKind = capabilities.TextDocumentSync?.Kind ?? TextDocumentSyncKind.None,
			SupportsDidOpenClose = openClose,
			SupportsDidSave = save is not null,
			SupportsWillSave = capabilities.TextDocumentSync is { WillSave: true },
			SupportsWillSaveWaitUntil = capabilities.TextDocumentSync is { WillSaveWaitUntil: true },
			DidSaveIncludesText = save?.IncludeText == true,
			SemanticTokenTypes = semanticTokenTypes,
			SemanticTokenModifiers = semanticTokenModifiers,
			SupportsCompletion = capabilities.CompletionProvider is not null,
			SupportsCompletionResolve = capabilities.CompletionProvider?.ResolveProvider == true,
			CompletionTriggerCharacters = Array.AsReadOnly(capabilities.CompletionProvider?.TriggerCharacters?.ToArray() ?? []),
			SupportsDocumentSymbols = capabilities.DocumentSymbolProvider?.IsSupported == true,
			SupportsWorkspaceSymbols = capabilities.WorkspaceSymbolProvider?.IsSupported == true,
			SupportsWorkspaceSymbolResolve = capabilities.WorkspaceSymbolProvider?.ResolveProvider == true,
			SupportsCodeActions = capabilities.CodeActionProvider?.IsSupported == true,
			SupportsCodeActionResolve = capabilities.CodeActionProvider?.ResolveProvider == true,
			CodeActionKinds = Array.AsReadOnly(capabilities.CodeActionProvider?.CodeActionKinds?.ToArray() ?? []),
			ExecuteCommandNames = Array.AsReadOnly(capabilities.ExecuteCommandProvider?.Commands?.ToArray() ?? []),
			SupportsReferences = capabilities.ReferencesProvider?.IsSupported == true,
			SupportsDocumentHighlights = capabilities.DocumentHighlightProvider?.IsSupported == true,
			SupportsSelectionRanges = capabilities.SelectionRangeProvider?.IsSupported == true,
			SupportsDocumentLinks = capabilities.DocumentLinkProvider?.IsSupported == true,
			SupportsDocumentLinkResolve = capabilities.DocumentLinkProvider?.ResolveProvider == true,
			SupportsInlayHints = capabilities.InlayHintProvider?.IsSupported == true,
			SupportsInlayHintResolve = capabilities.InlayHintProvider?.ResolveProvider == true,
			SupportsInlineCompletions = capabilities.InlineCompletionProvider?.IsSupported == true,
			SupportsCodeLenses = capabilities.CodeLensProvider?.IsSupported == true,
			SupportsCodeLensResolve = capabilities.CodeLensProvider?.ResolveProvider == true,
			SupportsDocumentColors = capabilities.ColorProvider?.IsSupported == true,
			SupportsLinkedEditing = capabilities.LinkedEditingRangeProvider?.IsSupported == true,
			SupportsInlineValues = capabilities.InlineValueProvider?.IsSupported == true,
			SupportsRename = capabilities.RenameProvider?.IsSupported == true,
			SupportsPrepareRename = capabilities.RenameProvider is { IsSupported: true, PrepareProvider: true },
			SupportsFormatting = capabilities.DocumentFormattingProvider?.IsSupported == true,
			SupportsRangeFormatting = capabilities.DocumentRangeFormattingProvider?.IsSupported == true,
			SupportsOnTypeFormatting = capabilities.DocumentOnTypeFormattingProvider is { FirstTriggerCharacter.Length: > 0 },
			OnTypeFormattingTriggerCharacters = ReadOnTypeFormattingTriggerCharacters(capabilities.DocumentOnTypeFormattingProvider),
			SupportsHover = capabilities.HoverProvider?.IsSupported == true,
			SupportsDefinition = capabilities.DefinitionProvider?.IsSupported == true,
			SupportsCallHierarchy = capabilities.CallHierarchyProvider?.IsSupported == true,
			SupportsTypeHierarchy = capabilities.TypeHierarchyProvider?.IsSupported == true,
			SupportsTypeDefinition = capabilities.TypeDefinitionProvider?.IsSupported == true,
			SupportsDeclaration = capabilities.DeclarationProvider?.IsSupported == true,
			SupportsImplementation = capabilities.ImplementationProvider?.IsSupported == true,
			SupportsSignatureHelp = capabilities.SignatureHelpProvider?.IsSupported == true,
			SignatureHelpTriggerCharacters = Array.AsReadOnly(capabilities.SignatureHelpProvider?.TriggerCharacters.ToArray() ?? []),
			SignatureHelpRetriggerCharacters = Array.AsReadOnly(capabilities.SignatureHelpProvider?.RetriggerCharacters.ToArray() ?? []),
			SupportsFoldingRanges = capabilities.FoldingRangeProvider?.IsSupported == true,
			SupportsSemanticTokensFull = supportsSemanticTokensFull,
			SupportsSemanticTokensDelta = supportsSemanticTokensDelta,
			SupportsSemanticTokensRange = supportsSemanticTokensRange,
			SupportsPullDiagnostics = capabilities.DiagnosticProvider?.IsSupported == true,
			SupportsWorkspaceDiagnostics = capabilities.DiagnosticProvider is { IsSupported: true, WorkspaceDiagnostics: true },
			FileOperations = ReadFileOperations(capabilities.Workspace?.FileOperations),

			SupportsWorkspaceFolderChanges =
				capabilities.Workspace is WorkspaceCapability { WorkspaceFolders: WorkspaceFoldersCapability { ChangeNotifications: true } },

			PullDiagnosticIdentifiers = capabilities.DiagnosticProvider is { IsSupported: true } diagnostics ? [diagnostics.Identifier] : [],
		};
	}
}
