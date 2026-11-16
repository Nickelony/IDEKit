using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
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
			[typeof(IReferenceProvider)],
			[typeof(IDocumentHighlightProvider)],
			[typeof(ISelectionRangeProvider)],
			[typeof(IDocumentLinkProvider)],
			[typeof(IRenameProvider)],
			[typeof(IFormattingProvider)],
			[typeof(IRangeFormattingProvider)],
			[typeof(IOnTypeFormattingProvider)],
			[typeof(IFoldingRangeProvider)],
			[typeof(IDiagnosticsSource)],
			[typeof(ISemanticTokensSource)],
			[typeof(ILanguageServerCapabilitiesSource)],
			[typeof(IDocumentSynchronizationTarget)],
			[typeof(IWorkspaceFolderTarget)],
			[typeof(IWillSaveTarget)],
			[typeof(IFileOperationTarget)],
			[typeof(ISemanticTokenRangeTarget)],
		];
	}

	[TestMethod]
	[DynamicData(nameof(InheritedContracts))]
	public void Aggregate_IsEachLanguageFeaturesContractAndSource(Type contract) =>
		Assert.IsTrue(contract.IsAssignableFrom(typeof(ILanguageServerFeatureProvider)), $"The aggregate must be {contract.Name}.");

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
		IReferenceProvider references = provider;
		IDocumentHighlightProvider documentHighlights = provider;
		ISelectionRangeProvider selectionRanges = provider;
		IDocumentLinkProvider documentLinks = provider;
		IRenameProvider rename = provider;
		IFormattingProvider formatting = provider;
		IRangeFormattingProvider rangeFormatting = provider;
		IOnTypeFormattingProvider onTypeFormatting = provider;
		IFoldingRangeProvider folding = provider;
		IDiagnosticsSource diagnostics = provider;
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
			references,
			documentHighlights,
			selectionRanges,
			documentLinks,
			rename,
			formatting,
			rangeFormatting,
			onTypeFormatting,
			folding,
			diagnostics,
			semanticTokens,
			capabilities
		);
	}
}
