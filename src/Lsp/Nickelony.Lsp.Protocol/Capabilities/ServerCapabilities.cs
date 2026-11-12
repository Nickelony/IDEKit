using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the subset of server capabilities that this package models.</summary>
public sealed record ServerCapabilities
{
	[JsonPropertyName("textDocumentSync")]
	public TextDocumentSyncCapability? TextDocumentSync { get; init; }

	[JsonPropertyName("completionProvider")]
	public CompletionProviderCapability? CompletionProvider { get; init; }

	[JsonPropertyName("hoverProvider")]
	public SupportedCapability? HoverProvider { get; init; }

	[JsonPropertyName("definitionProvider")]
	public SupportedCapability? DefinitionProvider { get; init; }

	[JsonPropertyName("documentHighlightProvider")]
	public SupportedCapability? DocumentHighlightProvider { get; init; }

	[JsonPropertyName("selectionRangeProvider")]
	public SupportedCapability? SelectionRangeProvider { get; init; }

	/// <summary>The document-link provider capability, including whether the server supports <c>documentLink/resolve</c>.</summary>
	[JsonPropertyName("documentLinkProvider")]
	public DocumentLinkProviderCapability? DocumentLinkProvider { get; init; }

	/// <summary>The inlay-hint provider capability, including whether the server supports <c>inlayHint/resolve</c>.</summary>
	[JsonPropertyName("inlayHintProvider")]
	public InlayHintProviderCapability? InlayHintProvider { get; init; }

	/// <summary>Whether the server supports <c>textDocument/inlineCompletion</c>.</summary>
	[JsonPropertyName("inlineCompletionProvider")]
	public SupportedCapability? InlineCompletionProvider { get; init; }

	/// <summary>The code-lens provider capability, including whether the server supports <c>codeLens/resolve</c>.</summary>
	[JsonPropertyName("codeLensProvider")]
	public CodeLensProviderCapability? CodeLensProvider { get; init; }

	/// <summary>Whether the server supports <c>textDocument/prepareCallHierarchy</c> and the requests that expand an item of the hierarchy.</summary>
	[JsonPropertyName("callHierarchyProvider")]
	public SupportedCapability? CallHierarchyProvider { get; init; }

	/// <summary>Whether the server supports <c>textDocument/prepareTypeHierarchy</c> and the requests that expand an item of the hierarchy.</summary>
	[JsonPropertyName("typeHierarchyProvider")]
	public SupportedCapability? TypeHierarchyProvider { get; init; }

	/// <summary>Whether the server supports <c>textDocument/documentColor</c> and <c>textDocument/colorPresentation</c>.</summary>
	[JsonPropertyName("colorProvider")]
	public SupportedCapability? ColorProvider { get; init; }

	/// <summary>Whether the server supports <c>textDocument/linkedEditingRange</c>.</summary>
	[JsonPropertyName("linkedEditingRangeProvider")]
	public SupportedCapability? LinkedEditingRangeProvider { get; init; }

	/// <summary>Whether the server supports <c>textDocument/inlineValue</c>.</summary>
	[JsonPropertyName("inlineValueProvider")]
	public SupportedCapability? InlineValueProvider { get; init; }

	[JsonPropertyName("typeDefinitionProvider")]
	public SupportedCapability? TypeDefinitionProvider { get; init; }

	[JsonPropertyName("declarationProvider")]
	public SupportedCapability? DeclarationProvider { get; init; }

	[JsonPropertyName("implementationProvider")]
	public SupportedCapability? ImplementationProvider { get; init; }

	[JsonPropertyName("documentSymbolProvider")]
	public SupportedCapability? DocumentSymbolProvider { get; init; }

	/// <summary>The workspace-symbol provider capability, including whether the server supports <c>workspaceSymbol/resolve</c>.</summary>
	[JsonPropertyName("workspaceSymbolProvider")]
	public WorkspaceSymbolProviderCapability? WorkspaceSymbolProvider { get; init; }

	/// <summary>The code-action provider capability, including whether the server supports <c>codeAction/resolve</c>.</summary>
	[JsonPropertyName("codeActionProvider")]
	public CodeActionProviderCapability? CodeActionProvider { get; init; }

	/// <summary>The commands the server executes through <c>workspace/executeCommand</c>.</summary>
	[JsonPropertyName("executeCommandProvider")]
	public ExecuteCommandProviderCapability? ExecuteCommandProvider { get; init; }

	[JsonPropertyName("referencesProvider")]
	public SupportedCapability? ReferencesProvider { get; init; }

	[JsonPropertyName("renameProvider")]
	public RenameProviderCapability? RenameProvider { get; init; }

	[JsonPropertyName("documentFormattingProvider")]
	public SupportedCapability? DocumentFormattingProvider { get; init; }

	[JsonPropertyName("documentRangeFormattingProvider")]
	public SupportedCapability? DocumentRangeFormattingProvider { get; init; }

	[JsonPropertyName("documentOnTypeFormattingProvider")]
	public DocumentOnTypeFormattingProviderCapability? DocumentOnTypeFormattingProvider { get; init; }

	[JsonPropertyName("signatureHelpProvider")]
	public SignatureHelpProviderCapability? SignatureHelpProvider { get; init; }

	[JsonPropertyName("foldingRangeProvider")]
	public SupportedCapability? FoldingRangeProvider { get; init; }

	[JsonPropertyName("semanticTokensProvider")]
	public SemanticTokensProviderCapability? SemanticTokensProvider { get; init; }

	/// <summary>The pull-diagnostics provider capability.</summary>
	/// <remarks>
	/// Only the presence is modeled; the object's inner fields are not.
	/// </remarks>
	[JsonPropertyName("diagnosticProvider")]
	public DiagnosticProviderCapability? DiagnosticProvider { get; init; }

	/// <summary>The position encoding the server selected for this session, when it advertised one.</summary>
	[JsonPropertyName("workspace")]
	public WorkspaceCapability? Workspace { get; init; }

	[JsonPropertyName("positionEncoding")]
	public string? PositionEncoding { get; init; }
}
