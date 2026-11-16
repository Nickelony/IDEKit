using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>A capability that the client honors when the server registers it dynamically.</summary>
/// <param name="Method">The method of the registration.</param>
/// <param name="ClientGroup">
/// The group of the client capabilities that holds the capability, <c>textDocument</c> or <c>workspace</c>.
/// </param>
/// <param name="ClientCapability">
/// The name of the client capability that advertises <c>dynamicRegistration</c> for the method.
/// </param>
/// <param name="ServerProperty">
/// The member of the server capabilities that the registration options take
/// the shape of, or <see langword="null"/> for a method that reaches the negotiated capabilities by another route.
/// </param>
/// <param name="Overlay">Copies the member the registration set from the overlay onto the capabilities.</param>
internal sealed record HonoredDynamicCapability(
	string Method,
	string ClientGroup,
	string ClientCapability,
	string? ServerProperty,
	Func<ServerCapabilities, ServerCapabilities, ServerCapabilities>? Overlay
)
{
	/// <summary>
	/// The capabilities the client honors, which is the one list that the advertised flags and the registration
	/// merge read.
	/// </summary>
	internal static IReadOnlyList<HonoredDynamicCapability> All { get; } =
	[
		new(
			Method: LspMethodNames.DidChangeWatchedFiles,
			ClientGroup: "workspace",
			ClientCapability: "didChangeWatchedFiles",
			ServerProperty: null,
			Overlay: null
		),

		new(
			Method: LspMethodNames.DocumentDiagnostic,
			ClientGroup: "textDocument",
			ClientCapability: "diagnostic",
			ServerProperty: "diagnosticProvider",
			Overlay: null
		),

		new(
			Method: LspMethodNames.WorkspaceSymbol,
			ClientGroup: "workspace",
			ClientCapability: "symbol",
			ServerProperty: "workspaceSymbolProvider",
			Overlay: static (target, overlay) => target with { WorkspaceSymbolProvider = overlay.WorkspaceSymbolProvider }
		),

		new(
			Method: LspMethodNames.Completion,
			ClientGroup: "textDocument",
			ClientCapability: "completion",
			ServerProperty: "completionProvider",
			Overlay: static (target, overlay) => target with { CompletionProvider = overlay.CompletionProvider }
		),

		new(
			Method: LspMethodNames.Hover,
			ClientGroup: "textDocument",
			ClientCapability: "hover",
			ServerProperty: "hoverProvider",
			Overlay: static (target, overlay) => target with { HoverProvider = overlay.HoverProvider }
		),

		new(
			Method: LspMethodNames.SignatureHelp,
			ClientGroup: "textDocument",
			ClientCapability: "signatureHelp",
			ServerProperty: "signatureHelpProvider",
			Overlay: static (target, overlay) => target with { SignatureHelpProvider = overlay.SignatureHelpProvider }
		),

		new(
			Method: LspMethodNames.Definition,
			ClientGroup: "textDocument",
			ClientCapability: "definition",
			ServerProperty: "definitionProvider",
			Overlay: static (target, overlay) => target with { DefinitionProvider = overlay.DefinitionProvider }
		),

		new(
			Method: LspMethodNames.DocumentHighlight,
			ClientGroup: "textDocument",
			ClientCapability: "documentHighlight",
			ServerProperty: "documentHighlightProvider",
			Overlay: static (target, overlay) => target with { DocumentHighlightProvider = overlay.DocumentHighlightProvider }
		),

		new(
			Method: LspMethodNames.SelectionRange,
			ClientGroup: "textDocument",
			ClientCapability: "selectionRange",
			ServerProperty: "selectionRangeProvider",
			Overlay: static (target, overlay) => target with { SelectionRangeProvider = overlay.SelectionRangeProvider }
		),

		new(
			Method: LspMethodNames.DocumentLink,
			ClientGroup: "textDocument",
			ClientCapability: "documentLink",
			ServerProperty: "documentLinkProvider",
			Overlay: static (target, overlay) => target with { DocumentLinkProvider = overlay.DocumentLinkProvider }
		),

		new(
			Method: LspMethodNames.InlayHint,
			ClientGroup: "textDocument",
			ClientCapability: "inlayHint",
			ServerProperty: "inlayHintProvider",
			Overlay: static (target, overlay) => target with { InlayHintProvider = overlay.InlayHintProvider }
		),

		new(
			Method: LspMethodNames.InlineCompletion,
			ClientGroup: "textDocument",
			ClientCapability: "inlineCompletion",
			ServerProperty: "inlineCompletionProvider",
			Overlay: static (target, overlay) => target with { InlineCompletionProvider = overlay.InlineCompletionProvider }
		),

		new(
			Method: LspMethodNames.CodeLens,
			ClientGroup: "textDocument",
			ClientCapability: "codeLens",
			ServerProperty: "codeLensProvider",
			Overlay: static (target, overlay) => target with { CodeLensProvider = overlay.CodeLensProvider }
		),

		new(
			Method: LspMethodNames.DocumentColor,
			ClientGroup: "textDocument",
			ClientCapability: "colorProvider",
			ServerProperty: "colorProvider",
			Overlay: static (target, overlay) => target with { ColorProvider = overlay.ColorProvider }
		),

		new(
			Method: LspMethodNames.LinkedEditingRange,
			ClientGroup: "textDocument",
			ClientCapability: "linkedEditingRange",
			ServerProperty: "linkedEditingRangeProvider",
			Overlay: static (target, overlay) => target with { LinkedEditingRangeProvider = overlay.LinkedEditingRangeProvider }
		),

		new(
			Method: LspMethodNames.InlineValue,
			ClientGroup: "textDocument",
			ClientCapability: "inlineValue",
			ServerProperty: "inlineValueProvider",
			Overlay: static (target, overlay) => target with { InlineValueProvider = overlay.InlineValueProvider }
		),

		new(
			Method: LspMethodNames.RangeFormatting,
			ClientGroup: "textDocument",
			ClientCapability: "rangeFormatting",
			ServerProperty: "documentRangeFormattingProvider",
			Overlay: static (target, overlay) => target with { DocumentRangeFormattingProvider = overlay.DocumentRangeFormattingProvider }
		),

		new(
			Method: LspMethodNames.OnTypeFormatting,
			ClientGroup: "textDocument",
			ClientCapability: "onTypeFormatting",
			ServerProperty: "documentOnTypeFormattingProvider",
			Overlay: static (target, overlay) => target with { DocumentOnTypeFormattingProvider = overlay.DocumentOnTypeFormattingProvider }
		),

		new(
			Method: LspMethodNames.PrepareCallHierarchy,
			ClientGroup: "textDocument",
			ClientCapability: "callHierarchy",
			ServerProperty: "callHierarchyProvider",
			Overlay: static (target, overlay) => target with { CallHierarchyProvider = overlay.CallHierarchyProvider }
		),

		new(
			Method: LspMethodNames.PrepareTypeHierarchy,
			ClientGroup: "textDocument",
			ClientCapability: "typeHierarchy",
			ServerProperty: "typeHierarchyProvider",
			Overlay: static (target, overlay) => target with { TypeHierarchyProvider = overlay.TypeHierarchyProvider }
		),

		new(
			Method: LspMethodNames.TypeDefinition,
			ClientGroup: "textDocument",
			ClientCapability: "typeDefinition",
			ServerProperty: "typeDefinitionProvider",
			Overlay: static (target, overlay) => target with { TypeDefinitionProvider = overlay.TypeDefinitionProvider }
		),

		new(
			Method: LspMethodNames.Declaration,
			ClientGroup: "textDocument",
			ClientCapability: "declaration",
			ServerProperty: "declarationProvider",
			Overlay: static (target, overlay) => target with { DeclarationProvider = overlay.DeclarationProvider }
		),

		new(
			Method: LspMethodNames.Implementation,
			ClientGroup: "textDocument",
			ClientCapability: "implementation",
			ServerProperty: "implementationProvider",
			Overlay: static (target, overlay) => target with { ImplementationProvider = overlay.ImplementationProvider }
		),

		new(
			Method: LspMethodNames.References,
			ClientGroup: "textDocument",
			ClientCapability: "references",
			ServerProperty: "referencesProvider",
			Overlay: static (target, overlay) => target with { ReferencesProvider = overlay.ReferencesProvider }
		),

		new(
			Method: LspMethodNames.DocumentSymbol,
			ClientGroup: "textDocument",
			ClientCapability: "documentSymbol",
			ServerProperty: "documentSymbolProvider",
			Overlay: static (target, overlay) => target with { DocumentSymbolProvider = overlay.DocumentSymbolProvider }
		),

		new(
			Method: LspMethodNames.CodeAction,
			ClientGroup: "textDocument",
			ClientCapability: "codeAction",
			ServerProperty: "codeActionProvider",
			Overlay: static (target, overlay) => target with { CodeActionProvider = overlay.CodeActionProvider }
		),

		new(
			Method: LspMethodNames.Formatting,
			ClientGroup: "textDocument",
			ClientCapability: "formatting",
			ServerProperty: "documentFormattingProvider",
			Overlay: static (target, overlay) => target with { DocumentFormattingProvider = overlay.DocumentFormattingProvider }
		),

		new(
			Method: LspMethodNames.Rename,
			ClientGroup: "textDocument",
			ClientCapability: "rename",
			ServerProperty: "renameProvider",
			Overlay: static (target, overlay) => target with { RenameProvider = overlay.RenameProvider }
		),

		new(
			Method: LspMethodNames.FoldingRange,
			ClientGroup: "textDocument",
			ClientCapability: "foldingRange",
			ServerProperty: "foldingRangeProvider",
			Overlay: static (target, overlay) => target with { FoldingRangeProvider = overlay.FoldingRangeProvider }
		),

		new(
			Method: LspMethodNames.SemanticTokens,
			ClientGroup: "textDocument",
			ClientCapability: "semanticTokens",
			ServerProperty: "semanticTokensProvider",
			Overlay: static (target, overlay) => target with { SemanticTokensProvider = overlay.SemanticTokensProvider }
		),
	];
}
