namespace Nickelony.Lsp.Provider;

/// <summary>Merges the capability snapshots of the members of a composite provider into one.</summary>
/// <remarks>
/// A flag is set when a member sets it, and a list of characters joins the lists of the members in member order
/// without a repeat. A member that is not available holds the empty snapshot, so it contributes nothing.
/// </remarks>
internal static class CapabilitiesMerger
{
	internal static LanguageServerFeatureProviderCapabilities Merge(IReadOnlyList<LanguageServerFeatureProviderCapabilities> held)
	{
		return new LanguageServerFeatureProviderCapabilities
		{
			SupportsHover = held.Any(static c => c.SupportsHover),
			SupportsDefinition = held.Any(static c => c.SupportsDefinition),
			SupportsTypeDefinition = held.Any(static c => c.SupportsTypeDefinition),
			SupportsDeclaration = held.Any(static c => c.SupportsDeclaration),
			SupportsImplementation = held.Any(static c => c.SupportsImplementation),
			SupportsSignatureHelp = held.Any(static c => c.SupportsSignatureHelp),
			SupportsReferences = held.Any(static c => c.SupportsReferences),
			SupportsDocumentHighlights = held.Any(static c => c.SupportsDocumentHighlights),
			SupportsSelectionRanges = held.Any(static c => c.SupportsSelectionRanges),
			SupportsDocumentLinks = held.Any(static c => c.SupportsDocumentLinks),
			SupportsInlayHints = held.Any(static c => c.SupportsInlayHints),
			SupportsInlineCompletions = held.Any(static c => c.SupportsInlineCompletions),
			SupportsCodeLenses = held.Any(static c => c.SupportsCodeLenses),
			SupportsDocumentColors = held.Any(static c => c.SupportsDocumentColors),
			SupportsLinkedEditing = held.Any(static c => c.SupportsLinkedEditing),
			SupportsInlineValues = held.Any(static c => c.SupportsInlineValues),
			SupportsCallHierarchy = held.Any(static c => c.SupportsCallHierarchy),
			SupportsTypeHierarchy = held.Any(static c => c.SupportsTypeHierarchy),
			SupportsRename = held.Any(static c => c.SupportsRename),
			SupportsPrepareRename = held.Any(static c => c.SupportsPrepareRename),
			SupportsCompletion = held.Any(static c => c.SupportsCompletion),
			SupportsCodeActions = held.Any(static c => c.SupportsCodeActions),
			SupportsDocumentSymbols = held.Any(static c => c.SupportsDocumentSymbols),
			SupportsWorkspaceSymbols = held.Any(static c => c.SupportsWorkspaceSymbols),
			SupportsFormatting = held.Any(static c => c.SupportsFormatting),
			SupportsRangeFormatting = held.Any(static c => c.SupportsRangeFormatting),
			SupportsOnTypeFormatting = held.Any(static c => c.SupportsOnTypeFormatting),
			SupportsFoldingRanges = held.Any(static c => c.SupportsFoldingRanges),
			SupportsSemanticTokensFull = held.Any(static c => c.SupportsSemanticTokensFull),
			SupportsSemanticTokensRange = held.Any(static c => c.SupportsSemanticTokensRange),
			CompletionTriggerCharacters = Join(held, static c => c.CompletionTriggerCharacters),
			OnTypeFormattingTriggerCharacters = Join(held, static c => c.OnTypeFormattingTriggerCharacters),
			SignatureHelpTriggerCharacters = Join(held, static c => c.SignatureHelpTriggerCharacters),
			SignatureHelpRetriggerCharacters = Join(held, static c => c.SignatureHelpRetriggerCharacters),
		};
	}

	/// <summary>Joins one list of characters over the snapshots without a repeat.</summary>
	internal static IReadOnlyList<string> Join(
		IReadOnlyList<LanguageServerFeatureProviderCapabilities> held,
		Func<LanguageServerFeatureProviderCapabilities, IReadOnlyList<string>> characters
	)
	{
		return [.. held.SelectMany(characters).Distinct(StringComparer.Ordinal)];
	}
}
