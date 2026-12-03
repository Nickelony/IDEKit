using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

namespace Nickelony.Lsp.Provider.Abstractions.Tests;

[TestClass]
public sealed class LanguageServerFeatureProviderContractTests
{
	public static IEnumerable<object[]> InheritedContracts()
	{
		return
		[
			[typeof(ICompletionProvider)],
			[typeof(IHoverProvider)],
			[typeof(IDefinitionProvider)],
			[typeof(ITypeDefinitionProvider)],
			[typeof(IDeclarationProvider)],
			[typeof(IImplementationProvider)],
			[typeof(ISignatureHelpProvider)],
			[typeof(ICodeActionProvider)],
			[typeof(IDocumentSymbolProvider)],
			[typeof(IWorkspaceSymbolProvider)],
			[typeof(IWorkspaceSymbolStreamingProvider)],
			[typeof(IWorkspaceSymbolReadiness)],
			[typeof(IReferenceProvider)],
			[typeof(IDocumentHighlightProvider)],
			[typeof(ISelectionRangeProvider)],
			[typeof(IDocumentLinkProvider)],
			[typeof(IInlayHintProvider)],
			[typeof(IInlineCompletionProvider)],
			[typeof(ICodeLensProvider)],
			[typeof(IDocumentColorProvider)],
			[typeof(IColorPresentationProvider)],
			[typeof(ILinkedEditingRangeProvider)],
			[typeof(IInlineValueProvider)],
			[typeof(ICallHierarchyProvider)],
			[typeof(ITypeHierarchyProvider)],
			[typeof(IRenameProvider)],
			[typeof(IFormattingProvider)],
			[typeof(IRangeFormattingProvider)],
			[typeof(IOnTypeFormattingProvider)],
			[typeof(IFoldingRangeProvider)],
			[typeof(IDiagnosticsSource)],
			[typeof(IWorkspaceDiagnosticsSource)],
			[typeof(IFeatureRefreshSource)],
			[typeof(ISemanticTokensSource)],
			[typeof(ILanguageServerCapabilitiesSource)],
			[typeof(IDocumentSynchronizationTarget)],
			[typeof(IWorkspaceFolderTarget)],
			[typeof(IWillSaveTarget)],
			[typeof(IFileOperationTarget)],
			[typeof(ISemanticTokensRangeTarget)],
		];
	}

	[TestMethod]
	[DynamicData(nameof(InheritedContracts))]
	public void Aggregate_IsEachLanguageFeaturesContractAndSource(Type contract) =>
		Assert.IsTrue(contract.IsAssignableFrom(typeof(ILanguageServerFeatureProvider)), $"The aggregate must be {contract.Name}.");

	public static IEnumerable<object[]> OptInContracts()
	{
		return
		[
			[typeof(ICodeActionResolver)],
			[typeof(ICodeActionCommandRunner)],
			[typeof(IWorkspaceSymbolResolver)],
			[typeof(IDocumentLinkResolver)],
			[typeof(IInlayHintResolver)],
			[typeof(ICodeLensResolver)],
			[typeof(ICompletionTriggerCharacters)],
			[typeof(ISignatureHelpTriggerCharacters)],
			[typeof(IOnTypeFormattingTriggerCharacters)],
		];
	}

	[TestMethod]
	[DynamicData(nameof(OptInContracts))]
	public void Aggregate_LeavesResolversAndTriggerCharactersToTheImplementer(Type contract) =>
		Assert.IsFalse(contract.IsAssignableFrom(typeof(ILanguageServerFeatureProvider)), $"The aggregate must not require {contract.Name}.");

	[TestMethod]
	public void Aggregate_DoesNotImplementTheDiagnosticsRequestContract()
	{
		Assert.IsFalse(
			typeof(IDiagnosticsProvider).IsAssignableFrom(typeof(ILanguageServerFeatureProvider)),
			"The source is the aggregate's one diagnostics surface."
		);
	}

	// A compile-time check of the same assignability: each line stops compiling when the aggregate stops being the contract.
	private static void AcceptEveryContract(ILanguageServerFeatureProvider provider)
	{
		ICompletionProvider completion = provider;
		IHoverProvider hover = provider;
		IDefinitionProvider definition = provider;
		ITypeDefinitionProvider typeDefinition = provider;
		IDeclarationProvider declaration = provider;
		IImplementationProvider implementation = provider;
		ISignatureHelpProvider signatureHelp = provider;
		ICodeActionProvider codeActions = provider;
		IDocumentSymbolProvider documentSymbols = provider;
		IWorkspaceSymbolProvider workspaceSymbols = provider;
		IWorkspaceSymbolStreamingProvider workspaceSymbolStream = provider;
		IWorkspaceSymbolReadiness workspaceSymbolReadiness = provider;
		IReferenceProvider references = provider;
		IDocumentHighlightProvider documentHighlights = provider;
		ISelectionRangeProvider selectionRanges = provider;
		IDocumentLinkProvider documentLinks = provider;
		IInlayHintProvider inlayHints = provider;
		IInlineCompletionProvider inlineCompletions = provider;
		ICodeLensProvider codeLenses = provider;
		IDocumentColorProvider documentColors = provider;
		IColorPresentationProvider colorPresentations = provider;
		ILinkedEditingRangeProvider linkedEditing = provider;
		IInlineValueProvider inlineValues = provider;
		ICallHierarchyProvider callHierarchy = provider;
		ITypeHierarchyProvider typeHierarchy = provider;
		IRenameProvider rename = provider;
		IFormattingProvider formatting = provider;
		IRangeFormattingProvider rangeFormatting = provider;
		IOnTypeFormattingProvider onTypeFormatting = provider;
		IFoldingRangeProvider folding = provider;
		IDiagnosticsSource diagnostics = provider;
		IWorkspaceDiagnosticsSource workspaceDiagnostics = provider;
		IFeatureRefreshSource featureRefresh = provider;
		ISemanticTokensSource semanticTokens = provider;
		ILanguageServerCapabilitiesSource capabilities = provider;

		_ = (
			completion,
			hover,
			definition,
			typeDefinition,
			declaration,
			implementation,
			signatureHelp,
			codeActions,
			documentSymbols,
			workspaceSymbols,
			workspaceSymbolStream,
			workspaceSymbolReadiness,
			references,
			documentHighlights,
			selectionRanges,
			documentLinks,
			inlayHints,
			inlineCompletions,
			codeLenses,
			documentColors,
			colorPresentations,
			linkedEditing,
			inlineValues,
			callHierarchy,
			typeHierarchy,
			rename,
			formatting,
			rangeFormatting,
			onTypeFormatting,
			folding,
			diagnostics,
			workspaceDiagnostics,
			featureRefresh,
			semanticTokens,
			capabilities
		);
	}
}
