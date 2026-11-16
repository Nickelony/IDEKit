namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Holds the LSP method strings of the lifecycle, the server-to-client messages and the client-to-server messages,
/// so each wire string exists once instead of being re-typed at every call site.
/// </summary>
/// <remarks>
/// <para>
/// A mistyped wire string degrades silently at runtime - a request falls back to its documented default - so the names
/// are centralized here to make a typo a compile error instead.
/// </para>
/// <para>
/// A host sends only the client-to-server methods
/// through <c>ILanguageServerClient.SendRequestAsync</c> and <c>ILanguageServerClient.SendNotificationAsync</c>.
/// The client sends the lifecycle methods and handles every server-to-client method itself, and a host that sent
/// <c>initialize</c> or <c>shutdown</c> through the send members would corrupt the session.
/// </para>
/// </remarks>
public static class LspMethodNames
{
	// Lifecycle
	public const string Initialize = "initialize";
	public const string Initialized = "initialized";
	public const string Shutdown = "shutdown";
	public const string Exit = "exit";

	// Server-to-client notifications and requests
	public const string PublishDiagnostics = "textDocument/publishDiagnostics";
	public const string Configuration = "workspace/configuration";
	public const string WorkspaceFolders = "workspace/workspaceFolders";
	public const string SemanticTokensRefresh = "workspace/semanticTokens/refresh";
	public const string DiagnosticRefresh = "workspace/diagnostic/refresh";
	public const string WorkspaceDiagnostic = "workspace/diagnostic";
	public const string InlayHintRefresh = "workspace/inlayHint/refresh";
	public const string CodeLensRefresh = "workspace/codeLens/refresh";
	public const string InlineValueRefresh = "workspace/inlineValue/refresh";
	public const string RegisterCapability = "client/registerCapability";
	public const string UnregisterCapability = "client/unregisterCapability";
	public const string WorkDoneProgressCreate = "window/workDoneProgress/create";
	public const string LogMessage = "window/logMessage";
	public const string ShowMessage = "window/showMessage";
	public const string ShowMessageRequest = "window/showMessageRequest";
	public const string ShowDocument = "window/showDocument";
	public const string ApplyEdit = "workspace/applyEdit";
	public const string TelemetryEvent = "telemetry/event";
	public const string Progress = "$/progress";
	public const string LogTrace = "$/logTrace";

	/// <summary>
	/// A nonstandard notification that some servers send during startup. The client ignores it and logs that it did.
	/// </summary>
	public const string Hello = "$/hello";

	// Client-to-server notifications
	public const string DidOpen = "textDocument/didOpen";
	public const string DidChange = "textDocument/didChange";
	public const string DidClose = "textDocument/didClose";
	public const string DidSave = "textDocument/didSave";
	public const string WillSave = "textDocument/willSave";
	public const string DidChangeConfiguration = "workspace/didChangeConfiguration";
	public const string DidChangeWatchedFiles = "workspace/didChangeWatchedFiles";
	public const string DidChangeWorkspaceFolders = "workspace/didChangeWorkspaceFolders";
	public const string WillCreateFiles = "workspace/willCreateFiles";
	public const string DidCreateFiles = "workspace/didCreateFiles";
	public const string WillRenameFiles = "workspace/willRenameFiles";
	public const string DidRenameFiles = "workspace/didRenameFiles";
	public const string WillDeleteFiles = "workspace/willDeleteFiles";
	public const string DidDeleteFiles = "workspace/didDeleteFiles";
	public const string SetTrace = "$/setTrace";

	// Client-to-server requests
	public const string Completion = "textDocument/completion";
	public const string CompletionResolve = "completionItem/resolve";
	public const string CodeAction = "textDocument/codeAction";
	public const string CodeActionResolve = "codeAction/resolve";
	public const string ExecuteCommand = "workspace/executeCommand";
	public const string DocumentSymbol = "textDocument/documentSymbol";
	public const string WorkspaceSymbol = "workspace/symbol";
	public const string WorkspaceSymbolResolve = "workspaceSymbol/resolve";
	public const string Formatting = "textDocument/formatting";
	public const string RangeFormatting = "textDocument/rangeFormatting";
	public const string OnTypeFormatting = "textDocument/onTypeFormatting";
	public const string Hover = "textDocument/hover";
	public const string Definition = "textDocument/definition";
	public const string TypeDefinition = "textDocument/typeDefinition";
	public const string Declaration = "textDocument/declaration";
	public const string Implementation = "textDocument/implementation";
	public const string References = "textDocument/references";
	public const string DocumentHighlight = "textDocument/documentHighlight";
	public const string SelectionRange = "textDocument/selectionRange";
	public const string DocumentLink = "textDocument/documentLink";
	public const string DocumentLinkResolve = "documentLink/resolve";
	public const string InlayHint = "textDocument/inlayHint";
	public const string InlayHintResolve = "inlayHint/resolve";
	public const string InlineCompletion = "textDocument/inlineCompletion";
	public const string DocumentColor = "textDocument/documentColor";
	public const string ColorPresentation = "textDocument/colorPresentation";
	public const string LinkedEditingRange = "textDocument/linkedEditingRange";
	public const string InlineValue = "textDocument/inlineValue";
	public const string CodeLens = "textDocument/codeLens";
	public const string CodeLensResolve = "codeLens/resolve";
	public const string PrepareCallHierarchy = "textDocument/prepareCallHierarchy";
	public const string IncomingCalls = "callHierarchy/incomingCalls";
	public const string OutgoingCalls = "callHierarchy/outgoingCalls";
	public const string PrepareTypeHierarchy = "textDocument/prepareTypeHierarchy";
	public const string Supertypes = "typeHierarchy/supertypes";
	public const string Subtypes = "typeHierarchy/subtypes";
	public const string PrepareRename = "textDocument/prepareRename";
	public const string Rename = "textDocument/rename";
	public const string SignatureHelp = "textDocument/signatureHelp";
	public const string FoldingRange = "textDocument/foldingRange";

	// The method under which a server registers its semantic-token provider dynamically; the requests use the full and range methods.
	public const string SemanticTokens = "textDocument/semanticTokens";
	public const string SemanticTokensFull = "textDocument/semanticTokens/full";
	public const string SemanticTokensFullDelta = "textDocument/semanticTokens/full/delta";
	public const string SemanticTokensRange = "textDocument/semanticTokens/range";
	public const string DocumentDiagnostic = "textDocument/diagnostic";
	public const string WillSaveWaitUntil = "textDocument/willSaveWaitUntil";
}
