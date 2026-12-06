namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Holds the LSP method strings of the lifecycle, the server-to-client messages and the client-to-server messages,
/// so each wire string exists once instead of being re-typed at every call site.
/// </summary>
/// <remarks>
/// <para>
/// A mistyped wire string degrades silently at runtime, because a request falls back to its documented default,
/// so the names are centralized here to make a typo a compile error instead.
/// </para>
/// <para>
/// A host sends only the client-to-server methods
/// through <c>ILanguageServerClient.SendRequestAsync</c> and <c>ILanguageServerClient.SendNotificationAsync</c>.
/// The client sends the lifecycle methods and handles every server-to-client method itself, and a host that sent
/// <c>initialize</c> or <c>shutdown</c> through the send members would corrupt the session.
/// <see cref="SemanticTokens"/> is the one name that no peer sends: it is the key under which a server registers
/// its semantic-token provider dynamically.
/// </para>
/// </remarks>
public static class LspMethodNames
{
	// Lifecycle
	/// <summary>The wire name of the <c>initialize</c> method.</summary>
	public const string Initialize = "initialize";

	/// <summary>The wire name of the <c>initialized</c> method.</summary>
	public const string Initialized = "initialized";

	/// <summary>The wire name of the <c>shutdown</c> method.</summary>
	public const string Shutdown = "shutdown";

	/// <summary>The wire name of the <c>exit</c> method.</summary>
	public const string Exit = "exit";

	// Server-to-client notifications and requests
	/// <summary>The wire name of the <c>textDocument/publishDiagnostics</c> method.</summary>
	public const string PublishDiagnostics = "textDocument/publishDiagnostics";

	/// <summary>The wire name of the <c>workspace/configuration</c> method.</summary>
	public const string Configuration = "workspace/configuration";

	/// <summary>The wire name of the <c>workspace/workspaceFolders</c> method.</summary>
	public const string WorkspaceFolders = "workspace/workspaceFolders";

	/// <summary>The wire name of the <c>workspace/semanticTokens/refresh</c> method.</summary>
	public const string SemanticTokensRefresh = "workspace/semanticTokens/refresh";

	/// <summary>The wire name of the <c>workspace/diagnostic/refresh</c> method.</summary>
	public const string DiagnosticRefresh = "workspace/diagnostic/refresh";

	/// <summary>The wire name of the <c>workspace/diagnostic</c> method.</summary>
	public const string WorkspaceDiagnostic = "workspace/diagnostic";

	/// <summary>The wire name of the <c>workspace/inlayHint/refresh</c> method.</summary>
	public const string InlayHintRefresh = "workspace/inlayHint/refresh";

	/// <summary>The wire name of the <c>workspace/codeLens/refresh</c> method.</summary>
	public const string CodeLensRefresh = "workspace/codeLens/refresh";

	/// <summary>The wire name of the <c>workspace/inlineValue/refresh</c> method.</summary>
	public const string InlineValueRefresh = "workspace/inlineValue/refresh";

	/// <summary>The wire name of the <c>client/registerCapability</c> method.</summary>
	public const string RegisterCapability = "client/registerCapability";

	/// <summary>The wire name of the <c>client/unregisterCapability</c> method.</summary>
	public const string UnregisterCapability = "client/unregisterCapability";

	/// <summary>The wire name of the <c>window/workDoneProgress/create</c> method.</summary>
	public const string WorkDoneProgressCreate = "window/workDoneProgress/create";

	/// <summary>The wire name of the <c>window/logMessage</c> method.</summary>
	public const string LogMessage = "window/logMessage";

	/// <summary>The wire name of the <c>window/showMessage</c> method.</summary>
	public const string ShowMessage = "window/showMessage";

	/// <summary>The wire name of the <c>window/showMessageRequest</c> method.</summary>
	public const string ShowMessageRequest = "window/showMessageRequest";

	/// <summary>The wire name of the <c>window/showDocument</c> method.</summary>
	public const string ShowDocument = "window/showDocument";

	/// <summary>The wire name of the <c>workspace/applyEdit</c> method.</summary>
	public const string ApplyEdit = "workspace/applyEdit";

	/// <summary>The wire name of the <c>telemetry/event</c> method.</summary>
	public const string TelemetryEvent = "telemetry/event";

	/// <summary>The wire name of the <c>$/progress</c> method.</summary>
	public const string Progress = "$/progress";

	/// <summary>The wire name of the <c>$/logTrace</c> method.</summary>
	public const string LogTrace = "$/logTrace";

	/// <summary>
	/// A nonstandard notification that some servers send during startup; the client ignores it and logs that it did.
	/// </summary>
	public const string Hello = "$/hello";

	// Client-to-server notifications
	/// <summary>The wire name of the <c>textDocument/didOpen</c> method.</summary>
	public const string DidOpen = "textDocument/didOpen";

	/// <summary>The wire name of the <c>textDocument/didChange</c> method.</summary>
	public const string DidChange = "textDocument/didChange";

	/// <summary>The wire name of the <c>textDocument/didClose</c> method.</summary>
	public const string DidClose = "textDocument/didClose";

	/// <summary>The wire name of the <c>textDocument/didSave</c> method.</summary>
	public const string DidSave = "textDocument/didSave";

	/// <summary>The wire name of the <c>textDocument/willSave</c> method.</summary>
	public const string WillSave = "textDocument/willSave";

	/// <summary>The wire name of the <c>workspace/didChangeConfiguration</c> method.</summary>
	public const string DidChangeConfiguration = "workspace/didChangeConfiguration";

	/// <summary>The wire name of the <c>workspace/didChangeWatchedFiles</c> method.</summary>
	public const string DidChangeWatchedFiles = "workspace/didChangeWatchedFiles";

	/// <summary>The wire name of the <c>workspace/didChangeWorkspaceFolders</c> method.</summary>
	public const string DidChangeWorkspaceFolders = "workspace/didChangeWorkspaceFolders";

	/// <summary>The wire name of the <c>workspace/willCreateFiles</c> method.</summary>
	public const string WillCreateFiles = "workspace/willCreateFiles";

	/// <summary>The wire name of the <c>workspace/didCreateFiles</c> method.</summary>
	public const string DidCreateFiles = "workspace/didCreateFiles";

	/// <summary>The wire name of the <c>workspace/willRenameFiles</c> method.</summary>
	public const string WillRenameFiles = "workspace/willRenameFiles";

	/// <summary>The wire name of the <c>workspace/didRenameFiles</c> method.</summary>
	public const string DidRenameFiles = "workspace/didRenameFiles";

	/// <summary>The wire name of the <c>workspace/willDeleteFiles</c> method.</summary>
	public const string WillDeleteFiles = "workspace/willDeleteFiles";

	/// <summary>The wire name of the <c>workspace/didDeleteFiles</c> method.</summary>
	public const string DidDeleteFiles = "workspace/didDeleteFiles";

	/// <summary>The wire name of the <c>$/setTrace</c> method.</summary>
	public const string SetTrace = "$/setTrace";

	// Client-to-server requests
	/// <summary>The wire name of the <c>textDocument/completion</c> method.</summary>
	public const string Completion = "textDocument/completion";

	/// <summary>The wire name of the <c>completionItem/resolve</c> method.</summary>
	public const string CompletionResolve = "completionItem/resolve";

	/// <summary>The wire name of the <c>textDocument/codeAction</c> method.</summary>
	public const string CodeAction = "textDocument/codeAction";

	/// <summary>The wire name of the <c>codeAction/resolve</c> method.</summary>
	public const string CodeActionResolve = "codeAction/resolve";

	/// <summary>The wire name of the <c>workspace/executeCommand</c> method.</summary>
	public const string ExecuteCommand = "workspace/executeCommand";

	/// <summary>The wire name of the <c>textDocument/documentSymbol</c> method.</summary>
	public const string DocumentSymbol = "textDocument/documentSymbol";

	/// <summary>The wire name of the <c>workspace/symbol</c> method.</summary>
	public const string WorkspaceSymbol = "workspace/symbol";

	/// <summary>The wire name of the <c>workspaceSymbol/resolve</c> method.</summary>
	public const string WorkspaceSymbolResolve = "workspaceSymbol/resolve";

	/// <summary>The wire name of the <c>textDocument/formatting</c> method.</summary>
	public const string Formatting = "textDocument/formatting";

	/// <summary>The wire name of the <c>textDocument/rangeFormatting</c> method.</summary>
	public const string RangeFormatting = "textDocument/rangeFormatting";

	/// <summary>The wire name of the <c>textDocument/onTypeFormatting</c> method.</summary>
	public const string OnTypeFormatting = "textDocument/onTypeFormatting";

	/// <summary>The wire name of the <c>textDocument/hover</c> method.</summary>
	public const string Hover = "textDocument/hover";

	/// <summary>The wire name of the <c>textDocument/definition</c> method.</summary>
	public const string Definition = "textDocument/definition";

	/// <summary>The wire name of the <c>textDocument/typeDefinition</c> method.</summary>
	public const string TypeDefinition = "textDocument/typeDefinition";

	/// <summary>The wire name of the <c>textDocument/declaration</c> method.</summary>
	public const string Declaration = "textDocument/declaration";

	/// <summary>The wire name of the <c>textDocument/implementation</c> method.</summary>
	public const string Implementation = "textDocument/implementation";

	/// <summary>The wire name of the <c>textDocument/references</c> method.</summary>
	public const string References = "textDocument/references";

	/// <summary>The wire name of the <c>textDocument/documentHighlight</c> method.</summary>
	public const string DocumentHighlight = "textDocument/documentHighlight";

	/// <summary>The wire name of the <c>textDocument/selectionRange</c> method.</summary>
	public const string SelectionRange = "textDocument/selectionRange";

	/// <summary>The wire name of the <c>textDocument/documentLink</c> method.</summary>
	public const string DocumentLink = "textDocument/documentLink";

	/// <summary>The wire name of the <c>documentLink/resolve</c> method.</summary>
	public const string DocumentLinkResolve = "documentLink/resolve";

	/// <summary>The wire name of the <c>textDocument/inlayHint</c> method.</summary>
	public const string InlayHint = "textDocument/inlayHint";

	/// <summary>The wire name of the <c>inlayHint/resolve</c> method.</summary>
	public const string InlayHintResolve = "inlayHint/resolve";

	/// <summary>The wire name of the <c>textDocument/inlineCompletion</c> method.</summary>
	public const string InlineCompletion = "textDocument/inlineCompletion";

	/// <summary>The wire name of the <c>textDocument/documentColor</c> method.</summary>
	public const string DocumentColor = "textDocument/documentColor";

	/// <summary>The wire name of the <c>textDocument/colorPresentation</c> method.</summary>
	public const string ColorPresentation = "textDocument/colorPresentation";

	/// <summary>The wire name of the <c>textDocument/linkedEditingRange</c> method.</summary>
	public const string LinkedEditingRange = "textDocument/linkedEditingRange";

	/// <summary>The wire name of the <c>textDocument/inlineValue</c> method.</summary>
	public const string InlineValue = "textDocument/inlineValue";

	/// <summary>The wire name of the <c>textDocument/codeLens</c> method.</summary>
	public const string CodeLens = "textDocument/codeLens";

	/// <summary>The wire name of the <c>codeLens/resolve</c> method.</summary>
	public const string CodeLensResolve = "codeLens/resolve";

	/// <summary>The wire name of the <c>textDocument/prepareCallHierarchy</c> method.</summary>
	public const string PrepareCallHierarchy = "textDocument/prepareCallHierarchy";

	/// <summary>The wire name of the <c>callHierarchy/incomingCalls</c> method.</summary>
	public const string CallHierarchyIncomingCalls = "callHierarchy/incomingCalls";

	/// <summary>The wire name of the <c>callHierarchy/outgoingCalls</c> method.</summary>
	public const string CallHierarchyOutgoingCalls = "callHierarchy/outgoingCalls";

	/// <summary>The wire name of the <c>textDocument/prepareTypeHierarchy</c> method.</summary>
	public const string PrepareTypeHierarchy = "textDocument/prepareTypeHierarchy";

	/// <summary>The wire name of the <c>typeHierarchy/supertypes</c> method.</summary>
	public const string TypeHierarchySupertypes = "typeHierarchy/supertypes";

	/// <summary>The wire name of the <c>typeHierarchy/subtypes</c> method.</summary>
	public const string TypeHierarchySubtypes = "typeHierarchy/subtypes";

	/// <summary>The wire name of the <c>textDocument/prepareRename</c> method.</summary>
	public const string PrepareRename = "textDocument/prepareRename";

	/// <summary>The wire name of the <c>textDocument/rename</c> method.</summary>
	public const string Rename = "textDocument/rename";

	/// <summary>The wire name of the <c>textDocument/signatureHelp</c> method.</summary>
	public const string SignatureHelp = "textDocument/signatureHelp";

	/// <summary>The wire name of the <c>textDocument/foldingRange</c> method.</summary>
	public const string FoldingRange = "textDocument/foldingRange";

	/// <summary>The wire name of the <c>textDocument/semanticTokens/full</c> method.</summary>
	public const string SemanticTokensFull = "textDocument/semanticTokens/full";

	/// <summary>The wire name of the <c>textDocument/semanticTokens/full/delta</c> method.</summary>
	public const string SemanticTokensFullDelta = "textDocument/semanticTokens/full/delta";

	/// <summary>The wire name of the <c>textDocument/semanticTokens/range</c> method.</summary>
	public const string SemanticTokensRange = "textDocument/semanticTokens/range";

	/// <summary>The wire name of the <c>textDocument/diagnostic</c> method.</summary>
	public const string DocumentDiagnostic = "textDocument/diagnostic";

	/// <summary>The wire name of the <c>textDocument/willSaveWaitUntil</c> method.</summary>
	public const string WillSaveWaitUntil = "textDocument/willSaveWaitUntil";

	// Registration keys
	/// <summary>
	/// The method under which a server registers its semantic-token provider dynamically, the wire name
	/// <c>textDocument/semanticTokens</c>.
	/// </summary>
	/// <remarks>
	/// It is no request: send <see cref="SemanticTokensFull"/>, <see cref="SemanticTokensFullDelta"/>
	/// or <see cref="SemanticTokensRange"/>.
	/// </remarks>
	public const string SemanticTokens = "textDocument/semanticTokens";
}
